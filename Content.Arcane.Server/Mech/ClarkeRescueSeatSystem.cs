using Content.Arcane.Shared.Mech;
using Content.Shared._Arcane.Mech;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Buckle.Components;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Mech;

[RegisterComponent]
public sealed partial class ClarkeRescueSeatComponent : Component
{
    public const string SeatId = "clarke-rescue-seat";

    public ContainerSlot Seat = default!;
    public EntityUid? LoadAction;
    public EntityUid? UnloadAction;
}

public sealed partial class ClarkeRescueSeatSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedActionsSystem _actions = default!;

    private static readonly EntProtoId LoadAction = "ArcaneActionClarkeLoadRescueSeat";
    private static readonly EntProtoId UnloadAction = "ArcaneActionClarkeUnloadRescueSeat";

    public override void Initialize()
    {
        SubscribeLocalEvent<ClarkeRescueSeatComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ClarkeRescueSeatComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<ClarkeRescueSeatComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<ClarkeRescueSeatComponent, ClarkeLoadRescueSeatEvent>(OnLoad);
        SubscribeLocalEvent<ClarkeRescueSeatComponent, ClarkeUnloadRescueSeatEvent>(OnUnload);
        SubscribeLocalEvent<ClarkeRescueSeatComponent, ContainerRelayMovementEntityEvent>(OnPassengerMove);
        SubscribeLocalEvent<ClarkeRescueSeatComponent, MechBrokenEvent>(OnBroken);
        SubscribeLocalEvent<ClarkeRescueSeatComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private void OnStartup(Entity<ClarkeRescueSeatComponent> ent, ref ComponentStartup args)
        => ent.Comp.Seat = _containers.EnsureContainer<ContainerSlot>(ent, ClarkeRescueSeatComponent.SeatId);

    private void OnInserted(Entity<ClarkeRescueSeatComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!TryComp<MechComponent>(ent, out var mech) || args.Container != mech.PilotSlot)
            return;

        _actions.AddAction(args.Entity, ref ent.Comp.LoadAction, LoadAction, ent.Owner);
        _actions.AddAction(args.Entity, ref ent.Comp.UnloadAction, UnloadAction, ent.Owner);
    }

    private void OnRemoved(Entity<ClarkeRescueSeatComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (TryComp<MechComponent>(ent, out var mech) && args.Container == mech.PilotSlot)
            Release(ent);
    }

    private void OnLoad(EntityUid uid, ClarkeRescueSeatComponent component, ClarkeLoadRescueSeatEvent args)
    {
        if (args.Handled || component.Seat.ContainedEntity != null ||
            !TryComp<MechComponent>(uid, out var mech) || mech.Broken || mech.Energy <= 0 ||
            mech.PilotSlot.ContainedEntity != args.Performer || !_blocker.CanConsciouslyPerformAction(args.Performer))
            return;

        const float reach = 1.5f;
        var origin = Transform(uid).Coordinates;
        EntityUid? closest = null;
        var closestDistance = float.PositiveInfinity;
        foreach (var target in _lookup.GetEntitiesInRange<HumanoidProfileComponent>(origin, reach, LookupFlags.Uncontained))
        {
            if (target.Owner == args.Performer || TerminatingOrDeleted(target) ||
                !(_mobs.IsCritical(target) || _mobs.IsDead(target)) || _containers.IsEntityInContainer(target) ||
                TryComp<BuckleComponent>(target, out var buckle) && buckle.Buckled ||
                TryComp<StrapComponent>(target, out var strap) && strap.BuckledEntities.Count > 0)
                continue;

            var transform = Transform(target);
            if (transform.Anchored || !origin.TryDistance(EntityManager, transform.Coordinates, out var distance) ||
                distance > reach || distance >= closestDistance || !_interaction.InRangeUnobstructed(uid, (target.Owner, transform), range: reach))
                continue;

            closest = target.Owner;
            closestDistance = distance;
        }

        if (closest is { } passenger)
            args.Handled = _containers.Insert(passenger, component.Seat);
    }

    private void OnUnload(EntityUid uid, ClarkeRescueSeatComponent component, ClarkeUnloadRescueSeatEvent args)
    {
        if (!args.Handled && TryComp<MechComponent>(uid, out var mech) && mech.PilotSlot.ContainedEntity == args.Performer)
            args.Handled = Release((uid, component));
    }

    private void OnPassengerMove(Entity<ClarkeRescueSeatComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (ent.Comp.Seat.ContainedEntity == args.Entity && _blocker.CanMove(args.Entity))
            Release(ent);
    }

    private void OnBroken(Entity<ClarkeRescueSeatComponent> ent, ref MechBrokenEvent args) => Release(ent);

    private void OnTerminating(Entity<ClarkeRescueSeatComponent> ent, ref EntityTerminatingEvent args) => Release(ent);

    private bool Release(Entity<ClarkeRescueSeatComponent> ent)
        => ent.Comp.Seat?.ContainedEntity is { } passenger && !TerminatingOrDeleted(passenger) &&
            _containers.Remove(passenger, ent.Comp.Seat, force: true, destination: _transform.GetMoverCoordinates(ent));
}
