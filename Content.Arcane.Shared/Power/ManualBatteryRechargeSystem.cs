using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable;
using Robust.Shared.Audio.Systems;

namespace Content.Arcane.Shared.Power;

public sealed partial class ManualBatteryRechargeSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Wieldable items reserve the initial use for wielding; recharging must run afterward.
        SubscribeLocalEvent<ManualBatteryRechargeComponent, UseInHandEvent>(OnUseInHand,
            after: [typeof(SharedWieldableSystem)]);
        SubscribeLocalEvent<ManualBatteryRechargeComponent, ManualBatteryRechargeDoAfterEvent>(OnDoAfter);
        SubscribeLocalEvent<ManualBatteryRechargeComponent, PowerCellChangedEvent>(OnPowerCellChanged);
        SubscribeLocalEvent<ManualBatteryRechargeComponent, GunShotEvent>(OnGunShot);
    }

    private void OnUseInHand(Entity<ManualBatteryRechargeComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (!TryGetRecharge(ent, args.User, out var battery, out _))
            return;

        // A second use cancels the existing cycle instead of starting parallel recharge actions.
        var doAfter = new DoAfterArgs(EntityManager, args.User, ent.Comp.Duration,
            new ManualBatteryRechargeDoAfterEvent(GetNetEntity(battery.Owner)), ent.Owner, used: ent.Owner)
        {
            NeedHand = true,
            BreakOnHandChange = true,
            BreakOnDropItem = true,
            BreakOnMove = ent.Comp.BreakOnMove,
            BreakOnDamage = ent.Comp.BreakOnDamage,
            RequireCanInteract = true,
            DistanceThreshold = null,
            BlockDuplicate = true,
            CancelDuplicate = true,
            MultiplyDelay = false,
        };

        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnDoAfter(Entity<ManualBatteryRechargeComponent> ent, ref ManualBatteryRechargeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used != ent.Owner ||
            !TryGetRecharge(ent, args.User, out var battery, out var amount) ||
            GetNetEntity(battery.Owner) != args.Battery)
            return;

        // Batteries that do not synchronize their charge cannot be predicted.
        if (_net.IsClient && !battery.Comp.NetSyncEnabled)
            return;

        args.Handled = true;
        if (_battery.ChangeCharge(battery.AsNullable(), amount) <= 0f)
            return;

        if (ent.Comp.RechargeSound != null)
        {
            if (battery.Comp.NetSyncEnabled)
                _audio.PlayPredicted(ent.Comp.RechargeSound, ent.Owner, args.User);
            else
                _audio.PlayPvs(ent.Comp.RechargeSound, ent.Owner);
        }

        args.Repeat = ent.Comp.RepeatUntilFull && !_battery.IsFull(battery.AsNullable());
    }

    private void OnPowerCellChanged(Entity<ManualBatteryRechargeComponent> ent, ref PowerCellChangedEvent args)
    {
        // Removing the active cell interrupts the cycle, even if it is reinserted before completion.
        if (!args.Ejected || HasComp<BatteryComponent>(ent))
            return;

        var holder = Transform(ent).ParentUid;
        if (!_hands.TryGetActiveItem(holder, out var held) || held != ent.Owner)
            return;

        CancelRecharge(ent.Owner, holder);
    }

    private void OnGunShot(Entity<ManualBatteryRechargeComponent> ent, ref GunShotEvent args)
    {
        if (ent.Comp.BreakOnShoot)
            CancelRecharge(ent.Owner, args.User);
    }

    private void CancelRecharge(EntityUid item, EntityUid user)
    {
        if (!TryComp<DoAfterComponent>(user, out var doAfters))
            return;

        foreach (var (id, doAfter) in doAfters.DoAfters)
        {
            if (doAfter.Cancelled || doAfter.Completed || doAfter.Args.Used != item ||
                doAfter.Args.Event is not ManualBatteryRechargeDoAfterEvent)
                continue;

            _doAfter.Cancel(user, id, doAfters);
            break;
        }
    }

    private bool TryGetRecharge(Entity<ManualBatteryRechargeComponent> ent, EntityUid user,
        out Entity<BatteryComponent> battery, out float amount)
    {
        battery = default;
        amount = 0f;
        if (!_hands.TryGetActiveItem(user, out var held) || held != ent.Owner ||
            _battery.GetBattery(ent.Owner) is not { } found ||
            !float.IsFinite(found.Comp.MaxCharge) || found.Comp.MaxCharge <= 0f ||
            ent.Comp.Duration <= TimeSpan.Zero ||
            _battery.IsFull(found.AsNullable()))
            return false;

        // Exactly one of the absolute and fractional charge parameters must be configured.
        if (ent.Comp.ChargePerCycle is { } absolute && ent.Comp.ChargeFractionPerCycle == null)
            amount = absolute;
        else if (ent.Comp.ChargePerCycle == null &&
                 ent.Comp.ChargeFractionPerCycle is { } fraction && fraction > 0f && fraction <= 1f)
            amount = fraction * found.Comp.MaxCharge;

        if (!float.IsFinite(amount) || amount <= 0f)
            return false;

        battery = found;
        return true;
    }
}
