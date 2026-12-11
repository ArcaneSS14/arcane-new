using Content.Shared.Mobs.Components;
using Content.Trauma.Common.Heretic;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Arcane.Shared.Mech;

public sealed partial class SharedSavannahSkyfallSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<SavannahSkyfallComponent, PreventCollideEvent>(OnCollide);
        SubscribeLocalEvent<SavannahSkyfallComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<SavannahSkyfallComponent, BeforeMovespeedModifierAppliedEvent>(OnSpeed);
    }

    public void SetAirborne(Entity<SavannahSkyfallComponent> ent, bool airborne)
    {
        if (ent.Comp.Airborne == airborne)
            return;

        ent.Comp.Airborne = airborne;
        Dirty(ent);
        RefreshContacts(ent);
    }

    private void OnCollide(Entity<SavannahSkyfallComponent> ent, ref PreventCollideEvent ev)
    {
        if (ent.Comp.Airborne && ev.OurFixture.Hard && ev.OtherFixture.Hard)
            ev.Cancelled = true;
    }

    private void OnState(Entity<SavannahSkyfallComponent> ent, ref AfterAutoHandleStateEvent ev)
        => RefreshContacts(ent);

    private void RefreshContacts(Entity<SavannahSkyfallComponent> ent)
    {
        if (ent.Comp.CollisionWasAirborne == ent.Comp.Airborne)
            return;

        ent.Comp.CollisionWasAirborne = ent.Comp.Airborne;
        _physics.RegenerateContacts((ent.Owner, null));
    }

    private void OnSpeed(Entity<SavannahSkyfallComponent> ent, ref BeforeMovespeedModifierAppliedEvent ev)
    {
        if (!ent.Comp.Airborne)
            return;

        ev.WalkModifier *= ent.Comp.AirSpeedMultiplier;
        ev.SprintModifier *= ent.Comp.AirSpeedMultiplier;
    }

    public bool CanLandAt(EntityUid chassis, EntityCoordinates point, EntityUid launchGrid)
    {
        if (!point.IsValid(EntityManager) || !TryComp<FixturesComponent>(chassis, out var fixtures) ||
            !TryComp<MapGridComponent>(launchGrid, out var grid))
            return false;

        var world = _transform.ToMapCoordinates(point);
        if (world.MapId == MapId.Nullspace || world.MapId != Transform(chassis).MapID ||
            !_map.TryFindGridAt(world, out var at, out _) || at != launchGrid ||
            !_map.TryGetTileRef(launchGrid, grid, world.Position, out var tile) || tile.Tile.IsEmpty)
            return false;

        var placement = new Robust.Shared.Physics.Transform(world.Position, _transform.GetWorldRotation(chassis));
        var query = (Chassis: chassis, System: this);
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard)
                continue;

            var filter = new QueryFilter { LayerBits = fixture.CollisionLayer, MaskBits = fixture.CollisionMask };
            for (var child = 0; child < fixture.Shape.ChildCount; child++)
            {
                if (!_lookup.ForEachFixtureIntersecting(world.MapId, fixture.Shape, child, placement, ref query,
                        new LandingQuery(), new FixtureQueryArgs(filter, IgnoreShapeSkin: true)))
                    return false;
            }
        }

        return true;
    }

    private readonly struct LandingQuery : IFixtureQueryCallback<(EntityUid Chassis, SharedSavannahSkyfallSystem System)>
    {
        public bool Invoke(ref (EntityUid Chassis, SharedSavannahSkyfallSystem System) data, in FixtureProxy fixture)
            => fixture.Entity == data.Chassis || !fixture.Fixture.Hard ||
                data.System.TerminatingOrDeleted(fixture.Entity) || data.System.HasComp<MobStateComponent>(fixture.Entity);
    }
}
