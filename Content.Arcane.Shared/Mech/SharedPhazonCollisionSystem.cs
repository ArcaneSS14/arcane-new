using Content.Shared.Actions;
using Content.Shared.Wall;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Arcane.Shared.Mech;

public sealed partial class PhazonPhaseActionEvent : InstantActionEvent;

public enum PhazonPhaseMode : byte
{
    Off,
    Active,
    Egress,
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class PhazonPhaseComponent : Component
{
    [AutoNetworkedField]
    public PhazonPhaseMode Mode;

    // Collision regeneration is necessary only when the permission to overlap walls changes.
    public bool AppliedPhaseCollision;
}

public sealed partial class SharedPhazonCollisionSystem : EntitySystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<PhazonPhaseComponent, PreventCollideEvent>(OnPreventCollide);
        SubscribeLocalEvent<PhazonPhaseComponent, AfterAutoHandleStateEvent>(OnPhaseState);
    }

    public void SetMode(Entity<PhazonPhaseComponent> ent, PhazonPhaseMode mode)
    {
        if (ent.Comp.Mode == mode)
            return;

        ent.Comp.Mode = mode;
        Dirty(ent);
        RefreshCollision(ent);
    }

    private void OnPhaseState(Entity<PhazonPhaseComponent> ent, ref AfterAutoHandleStateEvent args)
        => RefreshCollision(ent);

    private void RefreshCollision(Entity<PhazonPhaseComponent> ent)
    {
        var phaseCollision = ent.Comp.Mode != PhazonPhaseMode.Off;
        if (ent.Comp.AppliedPhaseCollision == phaseCollision)
            return;

        ent.Comp.AppliedPhaseCollision = phaseCollision;
        _physics.RegenerateContacts((ent.Owner, null));
    }

    private void OnPreventCollide(Entity<PhazonPhaseComponent> ent, ref PreventCollideEvent args)
    {
        if (ent.Comp.Mode != PhazonPhaseMode.Off && args.OurFixture.Hard && args.OtherFixture.Hard &&
            IsPhaseWall(args.OtherEntity))
            args.Cancelled = true;
    }

    public bool OverlapsWall(EntityUid uid)
    {
        if (!TryComp<FixturesComponent>(uid, out var fixtures))
            return false;

        var xform = Transform(uid);
        if (xform.MapID == MapId.Nullspace)
            return false;

        var (position, rotation) = _transform.GetWorldPositionRotation(xform);
        var world = new Robust.Shared.Physics.Transform(position, rotation);
        var query = (System: this, Self: uid);
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard)
                continue;

            var filter = new QueryFilter
            {
                LayerBits = fixture.CollisionLayer,
                MaskBits = fixture.CollisionMask,
            };

            for (var child = 0; child < fixture.Shape.ChildCount; child++)
            {
                if (!_lookup.ForEachFixtureIntersecting(xform.MapID, fixture.Shape, child, world, ref query,
                    new WallOverlapCallback(), new FixtureQueryArgs(filter, IgnoreShapeSkin: true)))
                    return true;
            }
        }

        return false;
    }

    private bool IsPhaseWall(EntityUid uid) => HasComp<WallComponent>(uid) && !TerminatingOrDeleted(uid);

    private readonly struct WallOverlapCallback : IFixtureQueryCallback<(SharedPhazonCollisionSystem System, EntityUid Self)>
    {
        public bool Invoke(ref (SharedPhazonCollisionSystem System, EntityUid Self) state, in FixtureProxy fixture)
            => fixture.Entity == state.Self || !state.System.IsPhaseWall(fixture.Entity);
    }
}
