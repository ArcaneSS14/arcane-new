using Content.Shared._Arcane.Administration;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Explosion.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Flash.Components;
using Content.Shared.Fluids.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IgnitionSource;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Kitchen.Components;
using Content.Shared.LandMines;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Payload.Components;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Tools.Components;
using Content.Shared.Trigger.Components;
using Content.Shared.Trigger.Components.Triggers;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Timing;

namespace Content.Arcane.Shared.Administration;

/// <summary>
/// Blocks restricted actions through directed events on punished bodies only.
/// </summary>
public sealed partial class SharedPunishmentRestrictionSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly FixedPoint2 RestrictedMeleeDamage = FixedPoint2.New(10);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PunishmentRestrictionComponent, ShotAttemptedEvent>(OnShotAttempt);
        SubscribeLocalEvent<PunishmentRestrictionComponent, ThrowAttemptEvent>(OnThrowAttempt);
        SubscribeLocalEvent<PunishmentRestrictionComponent, BeforeThrowEvent>(OnBeforeThrow);
        SubscribeLocalEvent<PunishmentRestrictionComponent, AttackAttemptEvent>(OnAttackAttempt);
        SubscribeLocalEvent<PunishmentRestrictionComponent, PickupAttemptEvent>(OnPickupAttempt);
        SubscribeLocalEvent<PunishmentRestrictionComponent, UseAttemptEvent>(OnUseAttempt);
        SubscribeLocalEvent<PunishmentRestrictionComponent, IsEquippingAttemptEvent>(OnEquipAttempt);
        SubscribeLocalEvent<PunishmentRestrictionComponent, InteractionAttemptEvent>(OnInteractionAttempt);
    }

    private void OnShotAttempt(Entity<PunishmentRestrictionComponent> ent, ref ShotAttemptedEvent args)
    {
        if (!ent.Comp.HardRestricted)
            return;

        args.Cancel();
        ShowBlockedPopup(ent);
    }

    private void OnThrowAttempt(Entity<PunishmentRestrictionComponent> ent, ref ThrowAttemptEvent args)
    {
        if (!ent.Comp.HardRestricted)
            return;

        args.Cancel();
        ShowBlockedPopup(ent);
    }

    private void OnBeforeThrow(Entity<PunishmentRestrictionComponent> ent, ref BeforeThrowEvent args)
    {
        if (!ent.Comp.HardRestricted)
            return;

        args.Cancelled = true;
        ShowBlockedPopup(ent);
    }

    private void OnAttackAttempt(Entity<PunishmentRestrictionComponent> ent, ref AttackAttemptEvent args)
    {
        if (!ent.Comp.HardRestricted)
            return;

        args.Cancel();
        ShowBlockedPopup(ent);
    }

    private void OnPickupAttempt(Entity<PunishmentRestrictionComponent> ent, ref PickupAttemptEvent args)
    {
        if (!ent.Comp.HardRestricted || !IsRestrictedSharedItem(args.Item))
            return;

        args.Cancel();
        if (args.ShowPopup)
            ShowBlockedPopup(ent);
    }

    private void OnUseAttempt(Entity<PunishmentRestrictionComponent> ent, ref UseAttemptEvent args)
    {
        if (!ent.Comp.HardRestricted || !IsRestrictedSharedItem(args.Used))
            return;

        args.Cancel();
        ShowBlockedPopup(ent);
    }

    private void OnEquipAttempt(Entity<PunishmentRestrictionComponent> ent, ref IsEquippingAttemptEvent args)
    {
        if (!ent.Comp.HardRestricted || !IsRestrictedSharedItem(args.Equipment))
            return;

        args.Cancel();
        ShowBlockedPopup(ent);
    }

    private void OnInteractionAttempt(Entity<PunishmentRestrictionComponent> ent, ref InteractionAttemptEvent args)
    {
        if (!ent.Comp.HardRestricted)
            return;

        if (!args.IsPulling && _hands.GetActiveItem(ent.Owner) is { } held && IsRestrictedSharedItem(held))
        {
            args.Cancelled = true;
            ShowBlockedPopup(ent);
            return;
        }

        if (args.Target is not { } target)
            return;

        var serverAttempt = new PunishmentInteractionAttemptEvent(target);
        RaiseLocalEvent(ent.Owner, ref serverAttempt);
        if (serverAttempt.Cancelled)
        {
            args.Cancelled = true;
            ShowBlockedPopup(ent);
            return;
        }

        if (TryComp<GasCanisterComponent>(target, out var canister))
        {
            if (args.IsPulling)
                return;

            // Empty-handed UI access and pulling remain available even for dangerous canisters.
            if (_hands.GetActiveItem(ent.Owner) == null || !HasDangerousGas(canister.Air))
                return;
        }
        else if (!IsRestrictedSharedInteractionTarget(ent.Owner, target, args.IsPulling))
            return;

        args.Cancelled = true;
        ShowBlockedPopup(ent);
    }

    /// <summary>
    /// Tests the shared item categories prohibited by hard punishment restrictions.
    /// </summary>
    public bool IsRestrictedSharedItem(EntityUid target)
    {
        // Safe gas tanks retain their normal rupture explosive and club damage without becoming prohibited weapons.
        var gasTank = TryComp<GasTankComponent>(target, out var tank);
        if (gasTank && HasDangerousGas(tank!.Air))
            return true;

        // Natural mob attacks are not held weapons and must not hide stripping interactions.
        var mob = HasComp<MobStateComponent>(target);
        if (HasComp<GunComponent>(target) || HasComp<BallisticAmmoProviderComponent>(target) ||
            HasComp<CartridgeAmmoComponent>(target) || !mob && HasComp<StaminaDamageOnHitComponent>(target) ||
            HasComp<FlashComponent>(target) || !gasTank && HasComp<ExplosiveComponent>(target) ||
            HasComp<LandMineComponent>(target) || HasComp<TriggerOnUseComponent>(target) ||
            HasComp<TriggerOnActivateComponent>(target) || HasComp<TwoStageTriggerComponent>(target) ||
            HasComp<TimerTriggerComponent>(target) || HasComp<WelderComponent>(target) ||
            HasComp<IgnitionSourceComponent>(target))
            return true;

        if (!gasTank && !mob && TryComp<MeleeWeaponComponent>(target, out var melee) && melee.Damage.GetTotal() >= RestrictedMeleeDamage)
            return true;

        if (TryComp<ItemToggleMeleeWeaponComponent>(target, out var toggle) &&
            toggle.ActivatedDamage?.GetTotal() >= RestrictedMeleeDamage)
            return true;

        if (HasComp<InjectorComponent>(target) || HasComp<PillComponent>(target) ||
            HasComp<FitsInDispenserComponent>(target) || HasComp<ReagentTankComponent>(target) ||
            HasComp<SprayComponent>(target) || HasComp<ChemicalPayloadComponent>(target) ||
            HasComp<ReagentGrinderComponent>(target))
            return true;

        if (HasComp<SolutionTransferComponent>(target) && !HasComp<EdibleComponent>(target))
            return true;

        return false;
    }

    private bool IsRestrictedSharedInteractionTarget(EntityUid user, EntityUid target, bool isPulling)
    {
        if (IsRestrictedSharedItem(target))
            return true;

        // The ingestion do-after targets the held food itself when eating or drinking voluntarily.
        return !isPulling && target != user && HasComp<MobStateComponent>(target) &&
            _hands.GetActiveItem(user) is { } held && target != held && HasComp<EdibleComponent>(held);
    }

    /// <summary>
    /// Whether a gas holder contains a meaningful quantity of plasma or tritium.
    /// </summary>
    public static bool HasDangerousGas(GasMixture air)
    {
        return air.GetMoles(Gas.Plasma) > Atmospherics.GasMinMoles ||
            air.GetMoles(Gas.Tritium) > Atmospherics.GasMinMoles;
    }

    /// <summary>
    /// Displays restriction feedback at most once per cooldown for this body.
    /// </summary>
    public void ShowBlockedPopup(Entity<PunishmentRestrictionComponent> ent)
    {
        if (_timing.CurTime < ent.Comp.NextPopupTime)
            return;

        ent.Comp.NextPopupTime = _timing.CurTime + PunishmentRestrictionComponent.PopupCooldown;
        _popup.PopupEntity(Loc.GetString("punishment-restriction-blocked-action"), ent, ent);
    }
}
