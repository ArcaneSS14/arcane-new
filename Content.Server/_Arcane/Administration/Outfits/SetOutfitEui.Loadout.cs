using System.Linq;
using Content.Server._Arcane.GameTicking;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Clothing;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Player;

namespace Content.Server.Administration.UI;

public sealed partial class SetOutfitEui
{
    [Dependency] private IDependencyCollection _dependencies = default!;

    private (RoleLoadout Loadout, RoleLoadoutPrototype Role)[] ResolveOutfitRoles(EntityUid target,
        StartingGearPrototype gear, bool ignoreLoadout)
    {
        var result = new List<(RoleLoadout, RoleLoadoutPrototype)>();
        var session = _entities.TryGetComponent<ActorComponent>(target, out var actor) ? actor.PlayerSession : null;
        HumanoidCharacterProfile? profile = null;
        IReadOnlyDictionary<string, RoleLoadout>? personal = null;
        foreach (var job in OutfitPresetLoadouts.GetJobs(gear, _prototypes))
        {
            if (!_prototypes.TryIndex<RoleLoadoutPrototype>(LoadoutSystem.GetJobPrototype(job.ID), out var role))
                continue;

            if (profile == null)
            {
                // The selected lobby character can change while this mind still owns the original body.
                if (session == null || session.AttachedEntity != target ||
                    !_entities.System<SharedMindSystem>().TryGetMind(session.UserId, out var mindId, out var mind) ||
                    mind.OriginalOwnerUserId != session.UserId || mind.OwnedEntity != target || mind.IsVisitingEntity ||
                    !_entities.TryGetComponent<SpawnLoadoutsComponent>(mindId, out var spawnLoadouts) ||
                    spawnLoadouts.Selection is not { } source ||
                    !_entities.TryGetComponent<HumanoidProfileComponent>(target, out var body) || body.Species != source.Species)
                    session = null;
                else if (!ignoreLoadout)
                    personal = source.Roles;

                profile = GetOutfitProfile(target);
            }

            if (session != null && personal != null && personal.TryGetValue(role.ID, out var saved))
            {
                var selected = saved.Clone();
                selected.Role = role.ID;
                selected.EnsureValid(profile, session, _dependencies);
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
