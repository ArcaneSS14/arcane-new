using Content.Shared.Projectiles;
using Content.Shared.Wall;
using Content.Shared.Weapons.Reflect;
using Content.Trauma.Shared.Projectiles;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Arcane.Shared.Weapons.Ranged.Ricochet;

/// <summary>
/// Routes wall contacts to native elastic physics while preserving the normal projectile hit path elsewhere.
/// </summary>
public sealed partial class ArcaneWallRicochetSystem : EntitySystem
{
    private const string BounceFixture = "bounce";

    [Dependency] private INetManager _net = default!;
    [Dependency] private PredictedProjectileSystem _projectiles = default!;
    [Dependency] private SharedBroadphaseSystem _broadphase = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<EntityUid> _rotateAfterSolve = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<ArcaneWallRicochetComponent, PreventCollideEvent>(OnPreventCollide);
        if (_net.IsClient)
            return;

        SubscribeLocalEvent<ArcaneWallRicochetComponent, StartCollideEvent>(OnStartCollide);
        SubscribeLocalEvent<ArcaneWallRicochetComponent, EndCollideEvent>(OnEndCollide);
        SubscribeLocalEvent<PhysicsUpdateAfterSolveEvent>(OnAfterSolve);
    }

    private void OnPreventCollide(Entity<ArcaneWallRicochetComponent> ent, ref PreventCollideEvent args)
    {
        if (!TryComp<FixturesComponent>(ent, out var fixtures) ||
            !fixtures.Fixtures.TryGetValue(BounceFixture, out var bounce))
            return;

        // Projectiles are server-authoritative. The hard fixture must not push
        // predicted mobs or objects on clients, which have no bounce budget.
        if (_net.IsClient)
        {
            if (ReferenceEquals(args.OurFixture, bounce))
                args.Cancelled = true;
            return;
        }

        var shouldBounce = args.OtherFixture.Hard &&
                           TryComp<ProjectileComponent>(ent, out var projectile) &&
                           !projectile.ProjectileSpent &&
                           !(projectile is { WasShot: false, Weapon: null, OnlyCollideWhenShot: true }) &&
                           HasComp<WallComponent>(args.OtherEntity) &&
                           !HasComp<ReflectComponent>(args.OtherEntity) &&
                           !projectile.IgnoredEntities.Contains(args.OtherEntity) &&
                           (ent.Comp.RemainingBounces > 0 || ent.Comp.ActiveContacts.ContainsKey(args.OtherEntity));

        if (ReferenceEquals(args.OurFixture, bounce))
        {
            if (!shouldBounce)
                args.Cancelled = true;
        }
        else if (shouldBounce &&
                 fixtures.Fixtures.TryGetValue(SharedProjectileSystem.ProjectileFixture, out var sensor) &&
                 ReferenceEquals(args.OurFixture, sensor))
        {
            args.Cancelled = true;
        }
    }

    private void OnStartCollide(Entity<ArcaneWallRicochetComponent> ent, ref StartCollideEvent args)
    {
        if (args.OurFixtureId != BounceFixture || !args.OtherFixture.Hard ||
            args.PointCount == 0 || TerminatingOrDeleted(ent) ||
            !TryComp<ProjectileComponent>(ent, out var projectile) || projectile.ProjectileSpent)
            return;

        if (ent.Comp.ActiveContacts.TryGetValue(args.OtherEntity, out var contacts))
        {
            ent.Comp.ActiveContacts[args.OtherEntity] = contacts + 1;
            return;
        }

        // Contacts for several walls can be admitted before their start events
        // run. Once the budget is spent, route such a new contact to the usual hit
        // handler as if it had reached the soft projectile fixture.
        if (ent.Comp.RemainingBounces <= 0)
        {
            _projectiles.DoHit((ent.Owner, projectile, args.OurBody), args.OtherEntity);
            return;
        }

        ent.Comp.ActiveContacts.Add(args.OtherEntity, 1);
        ent.Comp.RemainingBounces--;
        _rotateAfterSolve.Add(ent.Owner);
    }

    private void OnEndCollide(Entity<ArcaneWallRicochetComponent> ent, ref EndCollideEvent args)
    {
        if (args.OurFixtureId != BounceFixture ||
            !ent.Comp.ActiveContacts.TryGetValue(args.OtherEntity, out var contacts))
            return;

        if (contacts > 1)
        {
            ent.Comp.ActiveContacts[args.OtherEntity] = contacts - 1;
            return;
        }

        ent.Comp.ActiveContacts.Remove(args.OtherEntity);
        // Keep the exhausted projectile's soft sensor off this wall until the
        // last hard contact has ended. Reconsider the previously filtered pair.
        if (ent.Comp.RemainingBounces == 0 && !TerminatingOrDeleted(ent) &&
            TryComp<PhysicsComponent>(ent, out var body) && body.CanCollide &&
            TryComp<FixturesComponent>(ent, out var fixtures) &&
            fixtures.Fixtures.TryGetValue(SharedProjectileSystem.ProjectileFixture, out var sensor))
            _broadphase.Refilter(ent, sensor);
    }

    private void OnAfterSolve(ref PhysicsUpdateAfterSolveEvent args)
    {
        if (_rotateAfterSolve.Count == 0)
            return;

        foreach (var uid in _rotateAfterSolve)
        {
            if (TerminatingOrDeleted(uid) ||
                !TryComp<PhysicsComponent>(uid, out var body) ||
                !TryComp<ProjectileComponent>(uid, out var projectile) ||
                body.LinearVelocity.IsLengthZero())
                continue;

            // Body linear velocity is stored in map axes relative to its parent.
            // Orient after the solver has supplied the actual outgoing velocity.
            _transform.SetWorldRotation(uid, body.LinearVelocity.ToWorldAngle() + projectile.Angle);
        }

        _rotateAfterSolve.Clear();
    }
}
