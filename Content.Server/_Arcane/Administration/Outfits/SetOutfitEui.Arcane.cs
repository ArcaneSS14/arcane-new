using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Clothing.Systems;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Eui;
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

    private EntityUid? _editorTarget;

    private void WatchEditorTarget()
    {
        if (_entities.TryGetEntity(_target, out _editorTarget))
            _entities.EntityDeleted += OnEditorTargetDeleted;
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
        if (_entities.TryGetComponent<HumanoidProfileComponent>(target, out var profile))
        {
            state.Species = profile.Species;
            state.Sex = profile.Sex;
        }

        var hands = _entities.System<SharedHandsSystem>();
        var slots = new List<OutfitHandSlot>();
        foreach (var id in hands.EnumerateHands(target.Value).Take(OutfitItemRules.MaxItems))
        {
            if (hands.TryGetHand(target.Value, id, out var hand))
                slots.Add(new OutfitHandSlot(id, hand.Value.Location));
        }

        state.Hands = slots.ToArray();
        state.JobEffects = GetAvailableJobEffects().ToArray();
        return state;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        if (msg is not (OutfitEditorMessage.Preset or OutfitEditorMessage.Custom or OutfitEditorMessage.InspectCard))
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
        if (msg is OutfitEditorMessage.InspectCard inspect)
        {
            SendMessage(new OutfitEditorMessage.CardData(inspect.RequestId, InspectPdaCard(target, inspect.Pda, inspect.Worn)));
            return;
        }

        if (msg is OutfitEditorMessage.Preset preset)
        {
            if (preset.Prototype is not { Length: > 0 and <= OutfitItemRules.MaxIdentifierLength } ||
                !_prototypes.TryIndex<StartingGearPrototype>(preset.Prototype, out var gear) || gear.Abstract ||
                !TryBuildReplacementPlan(target, preset.Overrides, allowEmpty: true, out var plan) ||
                !ValidateCardEdit(target, preset.Card, preset.Overrides, gear) ||
                !ValidateJobEffects(target, preset.ApplySpecial, preset.Effects) ||
                !_entities.System<OutfitSystem>().SetStandardOutfit(target, gear.ID, preset.ApplySpecial))
            {
                SendMessage(new OutfitEditorMessage.Rejected(false));
                return;
            }

            _logs.Add(LogType.AdminCommands, LogImpact.Medium,
                $"Admin {Player.Name} equipped {_entities.ToPrettyString(target)} with preset {gear.ID}, specials: {preset.ApplySpecial}");
            if (ApplyReplacements(target, plan, out _) && ApplyCardEdit(target, preset.Card) &&
                ApplyJobEffects(target, preset.Effects, out _))
                Close();
            else
                SendMessage(new OutfitEditorMessage.Rejected(true));
            return;
        }

        var custom = (OutfitEditorMessage.Custom) msg;
        if (!TryBuildReplacementPlan(target, custom.Items, allowEmpty: custom.Card != null || custom.Effects is { Length: > 0 }, out var customPlan) ||
            !ValidateJobEffects(target, false, custom.Effects) ||
            !ValidateCardEdit(target, custom.Card, custom.Items, null))
        {
            SendMessage(new OutfitEditorMessage.Rejected(false));
            return;
        }

        var itemsApplied = ApplyReplacements(target, customPlan, out var changed);
        var cardApplied = itemsApplied && ApplyCardEdit(target, custom.Card);
        var effectsChanged = false;
        if (cardApplied && ApplyJobEffects(target, custom.Effects, out effectsChanged))
            Close();
        else
            SendMessage(new OutfitEditorMessage.Rejected(changed || effectsChanged || cardApplied && custom.Card != null));
    }

    private bool TryBuildReplacementPlan(EntityUid target, OutfitItemSelection[]? items, bool allowEmpty,
        out List<(OutfitItemSelection Item, SlotDefinition? Slot, EntityPrototype Prototype)> plan)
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
                if (!hands.TryGetHand(target, item.Slot, out var hand) ||
                    whitelists.IsWhitelistFail(hand.Value.Whitelist, prototype) ||
                    whitelists.IsWhitelistPass(hand.Value.Blacklist, prototype))
                    return false;
            }
            else
            {
                slot = Array.Find(definitions, def => def.Name.Id == item.Slot && def.ShowInWindow);
                if (slot == null || !OutfitItemRules.Fits(prototype, slot, _components, _prototypes, whitelists))
                    return false;
            }

            plan.Add((item, slot, prototype));
        }

        return true;
    }

    private bool ApplyReplacements(EntityUid target,
        List<(OutfitItemSelection Item, SlotDefinition? Slot, EntityPrototype Prototype)> plan, out bool changed)
    {
        changed = false;
        var failed = false;
        var inventory = _entities.System<InventorySystem>();
        var hands = _entities.System<SharedHandsSystem>();
        // Equip prerequisites before pockets and suit storage.
        foreach (var (selection, slot, prototype) in plan.OrderBy(item => item.Slot?.DependsOn != null))
        {
            var coords = _entities.GetComponent<TransformComponent>(target).Coordinates;
            var spawned = _entities.SpawnAtPosition(prototype.ID, coords);
            if (selection.Disguise != null)
                _entities.System<ChameleonClothingSystem>().SetSelectedPrototype(spawned, selection.Disguise);
            if (!string.IsNullOrWhiteSpace(selection.CustomName))
                _entities.System<ChameleonClothingSystem>().SetOutfitItemName(spawned, selection.CustomName.Trim());

            var equipped = selection.Hand
                ? ReplaceHandItem(hands, target, selection.Slot, spawned)
                : ReplaceWornItem(inventory, target, slot!, spawned);
            if (!equipped)
            {
                _entities.DeleteEntity(spawned);
                failed = true;
                continue;
            }

            changed = true;
            _logs.Add(LogType.AdminCommands, LogImpact.Medium,
                $"Admin {Player.Name} equipped {_entities.ToPrettyString(target)} with {_entities.ToPrettyString(spawned)} in {selection.Slot}");
        }

        return !failed;
    }

    private static bool ReplaceHandItem(SharedHandsSystem hands, EntityUid target, string slot, EntityUid item)
    {
        var previous = hands.GetHeldItem(target, slot);
        if (previous != null && !hands.TryDrop(target, slot, checkActionBlocker: false, doDropInteraction: false))
            return false;

        if (hands.TryPickup(target, item, slot, checkActionBlocker: false, animate: false))
            return true;

        if (previous != null)
            hands.TryPickup(target, previous.Value, slot, checkActionBlocker: false, animate: false);
        return false;
    }

    private static bool ReplaceWornItem(InventorySystem inventory, EntityUid target, SlotDefinition slot, EntityUid item)
    {
        var name = slot.Name.Id;
        if (!inventory.CanEquip(target, item, name, out _, assumeEmpty: true))
            return false;

        inventory.TryGetSlotEntity(target, name, out var previous);
        if (previous != null && !inventory.TryUnequip(target, name, silent: true, force: true))
            return false;

        if (inventory.TryEquip(target, item, name, silent: true, force: true))
            return true;

        if (previous != null)
            inventory.TryEquip(target, previous.Value, name, silent: true, force: true);
        return false;
    }
}
