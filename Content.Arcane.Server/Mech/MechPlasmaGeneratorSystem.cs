using System.Diagnostics.CodeAnalysis;
using Content.Arcane.Shared.Mech;
using Content.Server.Mech.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Interaction;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Mech;

public sealed partial class MechPlasmaGeneratorSystem : EntitySystem
{
    [Dependency] private MechSystem _mechs = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IGameTiming _clock = default!;

    private static readonly ProtoId<StackPrototype> Plasma = "Plasma";
    private static readonly TimeSpan Cycle = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        SubscribeLocalEvent<MechPlasmaGeneratorComponent, InteractUsingEvent>(OnRefuel);
        SubscribeLocalEvent<MechPlasmaGeneratorComponent, MechEquipmentRemovedEvent>(OnDetach);
        SubscribeLocalEvent<MechPlasmaGeneratorComponent, MechEquipmentUiStateReadyEvent>(OnState);
        SubscribeLocalEvent<MechPlasmaGeneratorComponent, MechEquipmentUiMessageRelayEvent>(OnMessage);
    }

    private void OnRefuel(Entity<MechPlasmaGeneratorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<StackComponent>(args.Used, out var stack) ||
            stack.StackTypeId != Plasma || stack.Unlimited)
            return;

        args.Handled = true;
        var count = Math.Min(stack.Count, (ent.Comp.Capacity - ent.Comp.Fuel) /
            MechPlasmaGeneratorComponent.FuelUnitsPerSheet);
        if (count <= 0 || !_stacks.TryUse((args.Used, stack), count))
            return;

        ent.Comp.Fuel += count * MechPlasmaGeneratorComponent.FuelUnitsPerSheet;
        _popup.PopupEntity(Loc.GetString("arcane-mech-plasma-generator-refuel", ("count", count)), ent, args.User);
    }

    private void OnDetach(Entity<MechPlasmaGeneratorComponent> ent, ref MechEquipmentRemovedEvent args)
        => ent.Comp.NextCycle = null;

    private static int FuelPercent(MechPlasmaGeneratorComponent comp)
        => comp.Fuel <= 0 || comp.Capacity <= 0 ? 0 : (int)Math.Ceiling(100d * comp.Fuel / comp.Capacity);

    private void OnState(Entity<MechPlasmaGeneratorComponent> ent, ref MechEquipmentUiStateReadyEvent args)
    {
        var canStart = ent.Comp.Fuel > 0 && TryGetHost(ent, out _, out var mech) && mech.MaxEnergy > 0;
        args.States.Add(GetNetEntity(ent), new MechPlasmaGeneratorUiState(
            ent.Comp.NextCycle != null, canStart, FuelPercent(ent.Comp)));
    }

    private void OnMessage(Entity<MechPlasmaGeneratorComponent> ent, ref MechEquipmentUiMessageRelayEvent args)
    {
        if (args.Message is not MechPlasmaGeneratorToggleMessage message ||
            !TryGetHost(ent, out var host, out var mech) || mech.PilotSlot.ContainedEntity != message.Actor ||
            !_mobs.IsAlive(message.Actor) || !_actionBlocker.CanComplexInteract(message.Actor))
            return;

        if (ent.Comp.NextCycle != null)
            ent.Comp.NextCycle = null;
        else if (ent.Comp.Fuel > 0 && mech.MaxEnergy > 0)
            ent.Comp.NextCycle = _clock.CurTime + Cycle;
        else
            return;

        _mechs.UpdateUserInterface(host, mech);
    }

    public override void Update(float frameTime)
    {
        var now = _clock.CurTime;
        var query = EntityQueryEnumerator<MechPlasmaGeneratorComponent>();
        while (query.MoveNext(out var uid, out var generator))
        {
            if (generator.NextCycle is not { } next || next > now)
                continue;

            if (!TryGetHost(uid, out var host, out var mech))
            {
                generator.NextCycle = null;
                continue;
            }

            var previousPercent = FuelPercent(generator);
            if (generator.Fuel <= 0 || mech.MaxEnergy <= 0)
            {
                generator.NextCycle = null;
                _mechs.UpdateUserInterface(host, mech);
                continue;
            }

            var charging = mech.Energy < mech.MaxEnergy;
            var cycleCost = charging ? generator.ChargingFuelPerSecond : generator.IdleFuelPerSecond;
            var used = Math.Min(generator.Fuel, cycleCost);
            generator.Fuel -= used;
            generator.NextCycle = generator.Fuel > 0 ? next + Cycle : null;

            // Debit before the battery update, which can refresh the equipment UI synchronously.
            if (charging && !_mechs.TryChangeEnergy(host,
                    generator.ChargePerSecond * used / cycleCost, mech))
            {
                generator.Fuel += used;
                generator.NextCycle = null;
                _mechs.UpdateUserInterface(host, mech);
            }
            else if (!charging && (previousPercent != FuelPercent(generator) || generator.NextCycle == null))
                _mechs.UpdateUserInterface(host, mech);
        }
    }

    private bool TryGetHost(EntityUid uid, out EntityUid host, [NotNullWhen(true)] out MechComponent? mech)
    {
        host = default;
        mech = null;
        mech = null;
        if (!TryComp<MechEquipmentComponent>(uid, out var equipment) || equipment.EquipmentOwner is not { } owner ||
            TerminatingOrDeleted(owner) || !TryComp(owner, out mech) || mech.Broken || mech.Integrity <= 0 ||
            !mech.EquipmentContainer.Contains(uid))
            return false;

        host = owner;
        return true;
    }
}
