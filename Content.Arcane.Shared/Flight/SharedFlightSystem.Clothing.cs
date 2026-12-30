using System;
using Content.Shared.Clothing;
using Content.Shared.Damage.Components;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Whitelist;
using Content.Trauma.Common.Carrying;
using Content.Trauma.Common.Heretic;

namespace Content.Arcane.Shared.Flight;

public abstract partial class SharedFlightSystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    private const int MaxCountedFlightHands = 2;

    [SubscribeLocalEvent]
    private void OnFlightClothingEquipped(Entity<FlightClothingModifierComponent> ent, ref ClothingGotEquippedEvent args)
    {
        RefreshFlightClothing(args.Wearer);
    }

    [SubscribeLocalEvent]
    private void OnFlightClothingUnequipped(Entity<FlightClothingModifierComponent> ent, ref ClothingGotUnequippedEvent args)
    {
        RefreshFlightClothing(args.Wearer);
    }

    [SubscribeLocalEvent]
    private void OnFlightClothingExamined(Entity<FlightClothingModifierComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var drainDelta = (int) MathF.Round((1f - ent.Comp.StaminaDrainModifier) * 100f);
        var speedDelta = (int) MathF.Round((ent.Comp.SpeedModifier - 1f) * 100f);

        if ((drainDelta > 0 || speedDelta > 0) && _whitelist.IsWhitelistFail(ent.Comp.WearerWhitelist, args.Examiner))
        {
            args.PushMarkup(Loc.GetString("flight-clothing-examine-incompatible"));
            return;
        }

        if (drainDelta > 0 && speedDelta > 0)
        {
            args.PushMarkup(Loc.GetString("flight-clothing-examine-both",
                ("stamina", drainDelta),
                ("speed", speedDelta)));
            return;
        }

        if (drainDelta > 0)
        {
            args.PushMarkup(Loc.GetString("flight-clothing-examine-stamina", ("stamina", drainDelta)));
            return;
        }

        if (speedDelta > 0)
            args.PushMarkup(Loc.GetString("flight-clothing-examine-speed", ("speed", speedDelta)));
    }

    private void RefreshFlightClothing(EntityUid wearer)
    {
        if (!TryComp<FlightComponent>(wearer, out var flight))
            return;

        _movementSpeed.RefreshWeightlessModifiers(wearer);

        if (!flight.On || flight.StaminaDrainRate <= 0f)
            return;

        (_, flight.ClothingStaminaDrainModifier) = GetFlightClothingModifiers(wearer);
        _stamina.ModifyStaminaDrain(wearer, flight.StaminaDrainKey, GetEffectiveFlightStaminaDrainRate(wearer, flight));
    }

    private (float SpeedModifier, float StaminaDrainModifier) GetFlightClothingModifiers(EntityUid uid)
    {
        var speedMod = 1f;
        var bestDrainReduction = 1f;
        var drainPenalty = 1f;

        var slots = _inventory.GetSlotEnumerator(uid, SlotFlags.All);
        while (slots.MoveNext(out var container, out var slot))
        {
            if (container.ContainedEntity is not { } item
                || !TryComp<FlightClothingModifierComponent>(item, out var mod)
                || (slot.SlotFlags & mod.RequiredSlots) == SlotFlags.NONE
                || _whitelist.IsWhitelistFail(mod.WearerWhitelist, uid))
                continue;

            speedMod *= mod.SpeedModifier;
            if (mod.StaminaDrainModifier < 1f)
                bestDrainReduction = MathF.Min(bestDrainReduction, mod.StaminaDrainModifier);
            else
                drainPenalty *= mod.StaminaDrainModifier;
        }

        return (speedMod, bestDrainReduction * drainPenalty);
    }

    private int GetOccupiedFlightHands(EntityUid uid)
    {
        if (!TryComp<HandsComponent>(uid, out var hands))
            return 0;

        var count = 0;
        foreach (var hand in hands.SortedHands)
        {
            if (_hands.GetHeldItem((uid, hands), hand) is not { } held)
                continue;

            // Virtual hands count when they support a real load, not when they are blocked by restraints or clothing.
            if (TryComp<VirtualItemComponent>(held, out var item)
                && !_hands.IsHolding((uid, hands), item.BlockingEntity)
                && !IsActiveFlightLoad(uid, item.BlockingEntity))
                continue;

            if (++count == MaxCountedFlightHands)
                break;
        }

        return count;
    }

    private bool IsActiveFlightLoad(EntityUid uid, EntityUid blocker)
    {
        var pulled = CompOrNull<PullerComponent>(uid)?.Pulling;
        var carried = CompOrNull<CarryingComponent>(uid)?.Carried;
        if (blocker == pulled || blocker == carried)
            return true;

        // A virtual item can represent an interaction proxy instead of the real load.
        return TryComp<TargetInteractionRelayComponent>(blocker, out var relay)
            && relay.RelayPulls
            && relay.RelayEntity is { } target
            && Exists(target)
            && (target == pulled || target == carried);
    }

    private float GetEffectiveFlightStaminaDrainRate(EntityUid uid, FlightComponent component)
    {
        var rate = component.StaminaDrainRate;
        if (component.StaminaDrainPerOccupiedHand > 0f)
            rate += component.StaminaDrainPerOccupiedHand * GetOccupiedFlightHands(uid);

        var modifier = 1f;
        var modified = false;
        foreach (var effect in _statusEffects.EnumerateStatusEffects<StaminaModifierStatusEffectComponent>(uid))
        {
            if (!effect.Comp1.Applied)
                continue;

            modified = true;
            modifier = Math.Max(modifier, effect.Comp2.Modifier);
        }

        if (modified)
            rate *= modifier * component.StaminaDrainMultiplier;

        return MathF.Max(0f, rate * component.ClothingStaminaDrainModifier);
    }
}
