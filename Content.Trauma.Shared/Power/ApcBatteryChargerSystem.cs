// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
// Arcane-Start
using Content.Arcane.Common.Construction;
using Content.Goobstation.Shared.Chemistry;
using Content.Shared.Construction.Events;
// Arcane-End

namespace Content.Trauma.Shared.Power;

public abstract partial class ApcBatteryChargerSystem : EntitySystem
{
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private EntityQuery<BatteryComponent> _batteryQuery = default!;

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<ApcBatteryChargerComponent> ent, ref MapInitEvent args)
    {
        UpdateDrawRate(ent, !_battery.IsFull(ent.Owner));
    }

    [SubscribeLocalEvent]
    private void OnRefreshChargeRate(Entity<ApcBatteryChargerComponent> ent, ref RefreshChargeRateEvent args)
    {
        args.NewChargeRate += ent.Comp.ChargeRate;
    }

    [SubscribeLocalEvent]
    private void OnBatteryStateChanged(Entity<ApcBatteryChargerComponent> ent, ref BatteryStateChangedEvent args)
    {
        UpdateDrawRate(ent, args.NewState != BatteryState.Full);
    }

    // Arcane-Start: Preserve the old energy dispenser's capacitor upgrade using the current APC charger.
    [SubscribeLocalEvent]
    private void OnPartsRefresh(Entity<ApcBatteryChargerComponent> ent, ref RefreshPartsEvent args)
    {
        if (!HasComp<EnergyReagentDispenserComponent>(ent))
            return;

        var baseRate = ent.Comp.BaseDrawRate ?? ent.Comp.DrawRate;
        ent.Comp.BaseDrawRate = baseRate;
        var tier = args.GetPartRating(MachinePartIds.Capacitor);
        var drawRate = baseRate * RefreshPartsEvent.GetPositiveTierMultiplier(tier);
        if (ent.Comp.DrawRate == drawRate)
            return;

        ent.Comp.DrawRate = drawRate;
        Dirty(ent);
        UpdateDrawRate(ent, !_battery.IsFull(ent.Owner));
    }

    [SubscribeLocalEvent]
    private void OnUpgradeExamine(Entity<ApcBatteryChargerComponent> ent, ref UpgradeExamineEvent args)
    {
        if (ent.Comp.BaseDrawRate is { } baseRate && baseRate > 0f)
            args.AddPercentageUpgrade("machine-upgrade-charging-speed", ent.Comp.DrawRate / baseRate);
    }
    // Arcane-End

    /// <summary>
    /// Update how much APC power the entity should draw if it's charging or not.
    /// </summary>
    public void UpdateDrawRate(Entity<ApcBatteryChargerComponent> ent, bool charging)
    {
        var drawRate = ent.Comp.IdleLoad;
        if (charging)
            drawRate += ent.Comp.DrawRate;

        _power.SetLoad(ent.Owner, drawRate);
        // assume it's either full or out of power and let power ramping correct it next tick
        // if it's actually out of power and this immediately calculated the real charge rate,
        // it might cause it to charge while not receiving any power
        // this only happens at 0/100% charge changes anyway so a tick delay doesnt matter for UX
        SetChargeRate(ent, 0f);
    }

    /// <summary>
    /// Calculate a battery's charge rate for a given received APC power.
    /// </summary>
    public float CalcChargeRate(Entity<ApcBatteryChargerComponent> ent, float power)
        => Math.Clamp((power - ent.Comp.IdleLoad) * ent.Comp.Efficiency,
            0f,
            Math.Max(1f, GetRemainingCharge(ent)));

    /// <summary>
    /// Update the battery's charge rate directly.
    /// </summary>
    public void SetChargeRate(Entity<ApcBatteryChargerComponent> ent, float rate)
    {
        if (rate == ent.Comp.ChargeRate)
            return;

        ent.Comp.ChargeRate = rate;
        Dirty(ent);
        _battery.RefreshChargeRate(ent.Owner);
    }

    private float GetRemainingCharge(EntityUid uid)
        => _batteryQuery.TryComp(uid, out var battery)
            ? battery.MaxCharge - _battery.GetCharge((uid, battery))
            : 0f;
}
