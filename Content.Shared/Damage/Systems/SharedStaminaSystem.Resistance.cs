using Content.Shared.Armor;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Events;
using Content.Shared.Inventory;

namespace Content.Shared.Damage.Systems;

public partial class SharedStaminaSystem
{
    private void InitializeResistance()
    {
        SubscribeLocalEvent<StaminaResistanceComponent, BeforeStaminaDamageEvent>(OnGetResistance);
        SubscribeLocalEvent<StaminaResistanceComponent, InventoryRelayedEvent<BeforeStaminaDamageEvent>>(RelayedResistance);
        SubscribeLocalEvent<StaminaResistanceComponent, ArmorExamineEvent>(OnArmorExamine);
        // Arcane-Start
        SubscribeLocalEvent<StaminaResistanceComponent, GetStaminaResistanceMultiplierEvent>(OnGetResistanceMultiplier);
        SubscribeLocalEvent<StaminaResistanceComponent, InventoryRelayedEvent<GetStaminaResistanceMultiplierEvent>>(RelayResistanceMultiplier);
        // Arcane-End
    }

    // Arcane-Start
    /// <summary>
    /// Queries innate and worn resistance without raising damage events or applying stamina damage.
    /// </summary>
    public float GetStaminaResistanceMultiplier(EntityUid uid)
    {
        var ev = new GetStaminaResistanceMultiplierEvent(1f);
        RaiseLocalEvent(uid, ref ev);
        return ev.Multiplier;
    }

    private static void OnGetResistanceMultiplier(Entity<StaminaResistanceComponent> ent, ref GetStaminaResistanceMultiplierEvent args)
    {
        args.Multiplier *= ent.Comp.DamageCoefficient;
    }

    private static void RelayResistanceMultiplier(Entity<StaminaResistanceComponent> ent, ref InventoryRelayedEvent<GetStaminaResistanceMultiplierEvent> args)
    {
        if (ent.Comp.Worn)
            OnGetResistanceMultiplier(ent, ref args.Args);
    }
    // Arcane-End

    private void OnGetResistance(Entity<StaminaResistanceComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        args.Value *= ent.Comp.DamageCoefficient;
    }

    private void RelayedResistance(Entity<StaminaResistanceComponent> ent, ref InventoryRelayedEvent<BeforeStaminaDamageEvent> args)
    {
        if (ent.Comp.Worn)
            OnGetResistance(ent, ref args.Args);
    }

    private void OnArmorExamine(Entity<StaminaResistanceComponent> ent, ref ArmorExamineEvent args)
    {
        var value = MathF.Round((1f - ent.Comp.DamageCoefficient) * 100, 1);

        if (value == 0)
            return;

        args.Msg.PushNewline();
        args.Msg.AddMarkupOrThrow(Loc.GetString(ent.Comp.Examine, ("value", MathF.Abs(value)), ("protect", value > 0))); // Trauma - custom examine params
    }
}
