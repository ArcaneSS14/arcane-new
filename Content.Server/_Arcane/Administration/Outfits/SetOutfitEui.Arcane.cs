using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Clothing.Systems;
using Content.Server.Chat.Managers;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Access.Components;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Eui;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Roles;
using Content.Shared.Whitelist;
using Robust.Server.Console;
using Robust.Shared.Prototypes;

namespace Content.Server.Administration.UI;

public sealed partial class SetOutfitEui
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IComponentFactory _components = default!;
    [Dependency] private IConGroupController _groups = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IAdminLogManager _logs = default!;
    [Dependency] private IChatManager _chat = default!;

    private EntityUid? _editorTarget;

    private bool WatchEditorTarget()
    {
        if (!_entities.TryGetEntity(_target, out _editorTarget) ||
            !_entities.TryGetComponent<MetaDataComponent>(_editorTarget, out var metadata) ||
            metadata.EntityLifeStage >= EntityLifeStage.Terminating ||
            !_entities.HasComponent<InventoryComponent>(_editorTarget))
            return false;

        _entities.EntityDeleted += OnEditorTargetDeleted;
        return true;
    }

    private void OnEditorTargetDeleted(Entity<MetaDataComponent> entity)
    {
        if (entity.Owner == _editorTarget)
            Close();
    }

    private SetOutfitEuiState BuildEditorState()
    {
        var state = new SetOutfitEuiState { TargetNetEntity = _target };
        if (!_entities.TryGetEntity(_target, out var target) ||
            !_entities.TryGetComponent<InventoryComponent>(target, out var inventory))
            return state;

        state.TargetName = _entities.GetComponent<MetaDataComponent>(target.Value).EntityName;
        state.Template = inventory.TemplateId;
        state.HasHands = _entities.HasComponent<HandsComponent>(target);
        if (_entities.TryGetComponent<HumanoidProfileComponent>(target, out var profile))
        {
            state.Species = profile.Species;
            state.Sex = profile.Sex;
        }

        var hands = _entities.System<SharedHandsSystem>();
        var providers = _entities.System<ExtraHandsEquipmentSystem>();
        var equipmentHands = providers.GetEquipmentHandIds(target.Value);
        var equipmentKeys = new Dictionary<string, string>(StringComparer.Ordinal);
        var slots = new List<OutfitHandSlot>();
        var equipment = new List<OutfitItemSelection>();
        var inventorySystem = _entities.System<InventorySystem>();
        if (inventorySystem.TryGetSlots(target.Value, out var definitions))
        {
            foreach (var slot in definitions.Where(slot => slot.ShowInWindow))
            {
                if (!inventorySystem.TryGetSlotEntity(target.Value, slot.Name.Id, out var entity))
                    continue;

                Capture(slot.Name.Id, hand: false, entity);
                foreach (var (name, _) in providers.GetEquipmentHandDefinitions(entity.Value))
                {
                    if (providers.TryResolveEquipmentHand(target.Value, slot.Name.Id, name, out var liveId))
                        equipmentKeys[liveId] = OutfitItemRules.EquipmentHandKey(slot.Name.Id, name);
                }
            }
        }

        foreach (var id in hands.EnumerateHands(target.Value).Take(OutfitItemRules.MaxItems))
        {
            if (!hands.TryGetHand(target.Value, id, out var hand))
                continue;

            var equipmentProvided = equipmentHands.Contains(id);
            if (equipmentProvided && !equipmentKeys.ContainsKey(id))
                continue;

            var key = equipmentKeys.GetValueOrDefault(id, id);
            slots.Add(new OutfitHandSlot(key, hand.Value.Location, equipmentProvided));
            Capture(key, hand: true, hands.GetHeldItem(target.Value, id, hideVirtualItems: true));
        }

        state.Hands = slots.ToArray();
        state.Equipment = equipment.ToArray();
        state.JobEffects = GetAvailableJobEffects().ToArray();
        return state;

        void Capture(string slot, bool hand, EntityUid? entity)
        {
            if (!_entities.TryGetComponent<MetaDataComponent>(entity, out var item) || item.EntityPrototype is not { } prototype)
                return;

            var chameleons = _entities.System<ChameleonClothingSystem>();
            var disguise = chameleons.GetOutfitDisguise(entity!.Value)?.Id;
            if (disguise != null && !chameleons.CanUseOutfitDisguise(prototype, disguise))
                disguise = null;
            var defaultName = disguise != null && _prototypes.TryIndex<EntityPrototype>(disguise, out var appearance)
                ? appearance.Name
                : prototype.Name;
            var name = !_entities.HasComponent<IdCardComponent>(entity) && item.EntityName != defaultName &&
                       item.EntityName.Length <= OutfitItemRules.MaxItemNameLength && !item.EntityName.Any(char.IsControl)
                ? item.EntityName
                : null;
            equipment.Add(new OutfitItemSelection(slot, prototype.ID, hand, name, disguise));
        }
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        if (msg is not (OutfitEditorMessage.Preset or OutfitEditorMessage.Custom or OutfitEditorMessage.InspectCard or OutfitEditorMessage.PreviewRequest))
        {
            base.HandleMessage(msg);
            return;
        }

        if (IsShutDown || !_groups.CanCommand(Player, "setoutfit") ||
            !_entities.TryGetEntity(_target, out var uid) ||
            _entities.GetComponent<MetaDataComponent>(uid.Value).EntityLifeStage >= EntityLifeStage.Terminating ||
            !_entities.HasComponent<InventoryComponent>(uid))
        {
            Close();
            return;
        }

        var target = uid.Value;
        if (msg is OutfitEditorMessage.PreviewRequest preview)
        {
            HandlePresetPreview(target, preview);
            return;
        }

        if (msg is OutfitEditorMessage.InspectCard inspect)
        {
            SendMessage(new OutfitEditorMessage.CardData(inspect.RequestId, InspectPdaCard(target, inspect.Pda, inspect.Worn)));
            return;
        }

        if (!_entities.System<SharedTransformSystem>().TryGetMapOrGridCoordinates(target, out var floor) ||
            _entities.IsQueuedForDeletion(target))
        {
            Reject(false);
            return;
        }

        if (msg is OutfitEditorMessage.Preset preset)
        {
            if (preset.Prototype is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
                !_prototypes.TryIndex<StartingGearPrototype>(preset.Prototype, out var gear) || gear.Abstract ||
                !TryBuildReplacementPlan(target, preset.Overrides, allowEmpty: true, out var overrides) ||
                !ValidateJobEffects(target, preset.ApplySpecial, preset.Effects))
            {
                Reject(false);
                return;
            }

            var roles = ResolveOutfitRoles(target, gear, preset.IgnoreLoadout);
            var layers = OutfitPresetLoadouts.GetLayers(gear, roles, _prototypes).ToArray();
            if (!TryResolvePreset(target, layers, overrides, out var plan, out var contents))
            {
                Reject(false);
                return;
            }

            if (!ValidateCardEdit(target, preset.Card, plan.Select(item => item.Item), preset: true, out var presetCardError))
            {
                Reject(false, presetCardError);
                return;
            }

            if (!ApplyReplacements(target, floor.Value, plan, preset.DropReplacedEquipment, out var itemsChanged, out var onFloor, out var issued))
            {
                Reject(itemsChanged);
                return;
            }

            onFloor += FillPresetStorage(floor.Value, issued, contents);
            ReportFloorItems(onFloor);
            FinishPreset(target, gear, roles, preset.ApplySpecial, issued);
            _logs.Add(LogType.AdminCommands, LogImpact.Medium,
                $"Admin {Player.Name} equipped {_entities.ToPrettyString(target)} with preset {gear.ID}, specials: {preset.ApplySpecial}");
            var cardApplied = ApplyCardEdit(target, preset.Card, issued);
            var effectsApplied = ApplyJobEffects(target, preset.Effects, out _);
            if (cardApplied && effectsApplied)
                Close();
            else
                Reject(true);
            return;
        }

        var custom = (OutfitEditorMessage.Custom) msg;
        if (!TryBuildReplacementPlan(target, custom.Items, allowEmpty: custom.Card != null || custom.Effects is { Length: > 0 }, out var customPlan) ||
            !ValidateJobEffects(target, false, custom.Effects))
        {
            Reject(false);
            return;
        }

        if (!ValidateCardEdit(target, custom.Card, custom.Items, preset: false, out var customCardError))
        {
            var currentCard = customCardError == OutfitEditorError.StaleCard && custom.Card is { LiveCard: not null } stale
                ? InspectPdaCard(target, stale.Pda, worn: true)
                : null;
            Reject(false, customCardError, currentCard);
            return;
        }

        if (!ApplyReplacements(target, floor.Value, customPlan, custom.DropReplacedEquipment, out var changed, out var customOnFloor, out var customIssued))
        {
            Reject(changed);
            return;
        }

        ReportFloorItems(customOnFloor);
        var customCardApplied = ApplyCardEdit(target, custom.Card, customIssued);
        var customEffectsApplied = ApplyJobEffects(target, custom.Effects, out var effectsChanged);
        if (customCardApplied && customEffectsApplied)
            Close();
        else
            Reject(changed || effectsChanged || customCardApplied && custom.Card != null);
    }

    private void ReportFloorItems(int count)
    {
        if (count > 0)
            _chat.DispatchServerMessage(Player, Loc.GetString("arcane-outfit-on-floor", ("count", count)));
    }

    private void Reject(bool partial, OutfitEditorError? error = null, OutfitPdaCard? currentCard = null)
    {
        SendMessage(new OutfitEditorMessage.Rejected(partial, error, currentCard));
        if (partial)
            StateDirty();
    }

    private sealed record Replacement(OutfitItemSelection Item, SlotDefinition? Slot, EntityPrototype Prototype, bool FloorOnly = false, bool FromEditor = false);

    private bool TryBuildReplacementPlan(EntityUid target, OutfitItemSelection[]? items, bool allowEmpty,
        out List<Replacement> plan)
    {
        plan = new();
        if (items == null || items.Length > OutfitItemRules.MaxItems || (!allowEmpty && items.Length == 0))
            return false;

        if (items.Length == 0)
            return true;

        var inventory = _entities.System<InventorySystem>();
        var hands = _entities.System<SharedHandsSystem>();
        var whitelists = _entities.System<EntityWhitelistSystem>();
        if (!inventory.TryGetSlots(target, out var definitions))
            return false;

        var equipmentHands = _entities.System<ExtraHandsEquipmentSystem>().GetEquipmentHandIds(target);
        var unique = new HashSet<(string, bool)>();
        foreach (var item in items)
        {
            if (item.Slot is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
                item.Prototype is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
                !unique.Add((item.Slot, item.Hand)) ||
                !_prototypes.TryIndex<EntityPrototype>(item.Prototype, out var prototype) ||
                !OutfitItemRules.IsItem(prototype, _components) ||
                item.CustomName is { } name && (name.Length > OutfitItemRules.MaxItemNameLength || name.Any(char.IsControl)) ||
                item.Disguise is { } disguise && (disguise.Length is 0 or > OutfitItemRules.MaxIdentifierLength ||
                    !_entities.System<ChameleonClothingSystem>().CanUseOutfitDisguise(prototype, disguise)))
                return false;

            SlotDefinition? slot = null;
            if (item.Hand)
            {
                if (!_entities.HasComponent<HandsComponent>(target))
                    return false;
                if (!OutfitItemRules.TryParseEquipmentHand(item.Slot, out _, out _) &&
                    (equipmentHands.Contains(item.Slot) || !hands.TryGetHand(target, item.Slot, out var hand) ||
                     whitelists.IsWhitelistFail(hand.Value.Whitelist, prototype) ||
                     whitelists.IsWhitelistPass(hand.Value.Blacklist, prototype)))
                    return false;
            }
            else
            {
                slot = Array.Find(definitions, def => def.Name.Id == item.Slot && def.ShowInWindow);
                if (slot == null || !OutfitItemRules.Fits(prototype, slot, _components, _prototypes, whitelists))
                    return false;
            }

            plan.Add(new Replacement(item, slot, prototype, FromEditor: true));
        }

        return true;
    }
}
