using Content.Arcane.Shared.Mech;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Mech.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Mech;

public sealed partial class MechReserveAirSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private IGameTiming _clock = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        SubscribeLocalEvent<MechReserveAirComponent, MechEquipmentInsertedEvent>(OnInstall);
        SubscribeLocalEvent<MechReserveAirComponent, MechEquipmentRemovedEvent>(OnRemove);
    }

    private void OnInstall(Entity<MechReserveAirComponent> ent, ref MechEquipmentInsertedEvent args)
    {
        if (TryComp<MechComponent>(args.Mech, out var mech) && mech.EquipmentContainer.Contains(ent))
            ent.Comp.NextRegulation = _clock.CurTime + Interval;
    }

    private void OnRemove(Entity<MechReserveAirComponent> ent, ref MechEquipmentRemovedEvent args)
        => ent.Comp.NextRegulation = null;

    public override void Update(float frameTime)
    {
        var now = _clock.CurTime;
        var query = EntityQueryEnumerator<MechReserveAirComponent, MechEquipmentComponent, GasTankComponent>();
        while (query.MoveNext(out var uid, out var regulator, out var equipment, out var tank))
        {
            if (regulator.NextRegulation is not { } next || next > now)
                continue;

            if (equipment.EquipmentOwner is not { } host ||
                TerminatingOrDeleted(host) || !TryComp<MechComponent>(host, out var mech) ||
                mech.Broken || mech.Integrity <= 0 || !mech.EquipmentContainer.Contains(uid))
            {
                regulator.NextRegulation = null;
                continue;
            }

            regulator.NextRegulation = now + Interval;

            if (mech.Airtight && mech.PilotSlot.ContainedEntity != null &&
                !tank.ReleaseValveOpen && !tank.IsConnected && TryComp<MechAirComponent>(host, out var cabin) &&
                _atmosphere.ReleaseGasTo(tank.Air, cabin.Air, regulator.CabinPressure))
                Dirty(uid, tank);
        }
    }
}
