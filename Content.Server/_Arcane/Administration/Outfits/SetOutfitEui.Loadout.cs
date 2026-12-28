using System.Linq;
using Content.Server.Preferences.Managers;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Clothing;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mind.Components;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Player;

namespace Content.Server.Administration.UI;

public sealed partial class SetOutfitEui
{
    [Dependency] private IServerPreferencesManager _preferences = default!;

    private (RoleLoadout Loadout, RoleLoadoutPrototype Role)[] ResolveOutfitRoles(EntityUid target,
        StartingGearPrototype gear, bool ignoreLoadout)
    {
        var result = new List<(RoleLoadout, RoleLoadoutPrototype)>();
        var session = _entities.TryGetComponent<ActorComponent>(target, out var actor) ? actor.PlayerSession : null;
        HumanoidCharacterProfile? profile = null;
        var personalized = false;
        foreach (var job in OutfitPresetLoadouts.GetJobs(gear, _prototypes))
        {
            if (!_prototypes.TryIndex<RoleLoadoutPrototype>(LoadoutSystem.GetJobPrototype(job.ID), out var role))
                continue;

            if (profile == null)
            {
                // A visitor controls the body without owning its character, even when both species match.
                if (session == null || session.AttachedEntity != target ||
                    (_entities.TryGetComponent<VisitingMindComponent>(target, out var visit) && visit.MindId != null) ||
                    !_entities.TryGetComponent<HumanoidProfileComponent>(target, out var body) ||
                    !_preferences.TryGetCachedPreferences(session.UserId, out var prefs) ||
                    !prefs.Characters.TryGetValue(prefs.SelectedCharacterIndex, out var saved) || saved.Species != body.Species)
                    session = null;
                else if (!ignoreLoadout)
                {
                    var selectedProfile = _preferences.GetValidatedSelectedCharacter(session);
                    if (selectedProfile.Species == body.Species)
                    {
                        profile = selectedProfile;
                        personalized = true;
                    }
                }
                profile ??= GetOutfitProfile(target);
            }

            if (personalized && profile.Loadouts.TryGetValue(role.ID, out var selected))
            {
                result.Add((selected, role));
                continue;
            }

            var defaults = new RoleLoadout(role.ID);
            defaults.SetDefault(profile, session, _prototypes);
            result.Add((defaults, role));
        }
        return result.ToArray();
    }

    private void HandlePresetPreview(EntityUid target, OutfitEditorMessage.PreviewRequest request)
    {
        if (request.Prototype is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
            !_prototypes.TryIndex<StartingGearPrototype>(request.Prototype, out var gear) || gear.Abstract ||
            !_entities.System<InventorySystem>().TryGetSlots(target, out var slots))
        {
            SendMessage(new OutfitEditorMessage.PreviewData(request.RequestId, null, []));
            return;
        }

        var roles = ResolveOutfitRoles(target, gear, request.IgnoreLoadout);
        var layers = OutfitPresetLoadouts.GetLayers(gear, roles, _prototypes).ToArray();
        var equipment = OutfitPresetLoadouts.GetEquipment(layers);
        var visible = slots.Where(slot => slot.ShowInWindow).Select(slot => slot.Name.Id).ToHashSet();
        foreach (var slot in equipment.Keys.Where(slot => !visible.Contains(slot)).ToArray())
            equipment.Remove(slot);
        SendMessage(new OutfitEditorMessage.PreviewData(request.RequestId, equipment,
            _entities.HasComponent<HandsComponent>(target) ? layers.SelectMany(layer => layer.Inhand).ToArray() : []));
    }
}
