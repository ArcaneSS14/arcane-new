using Content.Arcane.Shared.Vehicles;
using Content.Goobstation.Shared.Vehicles;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Examine;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Vehicles;

public sealed partial class PitbikeSystem
{
    [Dependency] private DamageableSystem _impactDamage = default!;
    [Dependency] private IGameTiming _impactTiming = default!;
    [Dependency] private IPrototypeManager _impactPrototypes = default!;
    [Dependency] private SharedPhysicsSystem _impactPhysics = default!;
    [Dependency] private SharedTransformSystem _impactTransform = default!;

    private static readonly ProtoId<DamageTypePrototype> ImpactBlunt = "Blunt";
    private static readonly TimeSpan ImpactCooldown = TimeSpan.FromSeconds(0.75);

    private void InitializeImpact()
    {
        SubscribeLocalEvent<PitbikeImpactComponent, StartCollideEvent>(OnPitbikeImpact);
        SubscribeLocalEvent<PitbikeImpactComponent, BreakageEventArgs>(OnImpactChassisBroken);
        SubscribeLocalEvent<PitbikeImpactComponent, DamageChangedEvent>(OnImpactDamageChanged);
        SubscribeLocalEvent<PitbikeImpactComponent, ExaminedEvent>(OnImpactExamined);
    }

    private bool IsImpactDisabled(EntityUid bike)
    {
        return TryComp<VehicleComponent>(bike, out var vehicle) && vehicle.IsBroken
            || TryComp<PitbikeImpactComponent>(bike, out var impact)
            && (impact.FrontWheelDamage >= impact.WheelDamageLimit || impact.RearWheelDamage >= impact.WheelDamageLimit);
    }

    private void OnPitbikeImpact(Entity<PitbikeImpactComponent> ent, ref StartCollideEvent args)
    {
        if (!args.OurFixture.Hard || !args.OtherFixture.Hard || args.PointCount == 0
            || _impactTiming.CurTime < ent.Comp.NextImpact
            || args.OurBody.LinearVelocity.LengthSquared() < ent.Comp.MinimumDamageSpeed * ent.Comp.MinimumDamageSpeed
            || !TryComp<PitbikeComponent>(ent, out var bike)
            || !TryComp<VehicleComponent>(ent, out var vehicle)
            || (!vehicle.EngineRunning && vehicle.Driver == null)
            || vehicle.Driver == args.OtherEntity)
        {
            return;
        }

        // Collision events are raised before solving; project relative velocity onto the
        // contact normal so fast glancing contact doesn't count as a full-speed crash.
        var normal = args.WorldNormal;
        var contactOffset = args.WorldPoints[0] - _impactTransform.GetWorldPosition(ent);
        if (Vector2.Dot(normal, contactOffset) < 0f)
            normal = -normal;

        var relativeVelocity = _impactPhysics.GetMapLinearVelocity(ent, args.OurBody)
            - _impactPhysics.GetMapLinearVelocity(args.OtherEntity, args.OtherBody);
        var closing = Vector2.Dot(relativeVelocity, normal);
        if (closing < ent.Comp.MinimumDamageSpeed)
            return;

        // A corner can yield several StartCollide events in one physics step.
        ent.Comp.NextImpact = _impactTiming.CurTime + ImpactCooldown;

        var blunt = _impactPrototypes.Index(ImpactBlunt);
        var approach = _impactTransform.GetWorldRotation(ent).ToWorldVec();
        var wheelAlignment = Vector2.Dot(normal, approach);

        if (closing >= ent.Comp.RiderDamageSpeed && vehicle.Driver is { } driver)
        {
            var riderDamage = Math.Clamp(7f + 5f * (closing - ent.Comp.RiderDamageSpeed), 7f, 20f);
            _impactDamage.TryChangeDamage(driver, new DamageSpecifier(blunt, riderDamage), origin: ent, canMiss: false);
        }

        if (closing >= ent.Comp.StructureDamageSpeed
            && Transform(args.OtherEntity).Anchored
            && HasComp<DestructibleComponent>(args.OtherEntity))
        {
            var structureDamage = Math.Clamp(30f + 12f * (closing - ent.Comp.StructureDamageSpeed), 30f, 55f);
            _impactDamage.TryChangeDamage(args.OtherEntity, new DamageSpecifier(blunt, structureDamage), origin: ent);
        }

        var chassisDamage = Math.Clamp(11f + 8f * (closing - ent.Comp.MinimumDamageSpeed), 11f, 45f);
        if (!_impactDamage.TryChangeDamage(ent.Owner, new DamageSpecifier(blunt, chassisDamage), out var applied, origin: args.OtherEntity))
            return;

        // Head-on and rear-end crashes strain the impacted wheel; a lateral hit shares the load.
        var appliedDamage = (float) applied.GetTotal();
        var frontShare = wheelAlignment switch
        {
            > 0.4f => 1f,
            < -0.4f => 0f,
            _ => 0.5f,
        };
        ent.Comp.FrontWheelDamage += appliedDamage * frontShare;
        ent.Comp.RearWheelDamage += appliedDamage * (1f - frontShare);

        if (IsImpactDisabled(ent))
            SetRunning((ent.Owner, bike), false);
    }

    private void OnImpactChassisBroken(Entity<PitbikeImpactComponent> ent, ref BreakageEventArgs args)
    {
        if (TryComp<PitbikeComponent>(ent, out var bike))
            SetRunning((ent.Owner, bike), false);
    }

    private void OnImpactDamageChanged(Entity<PitbikeImpactComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased || _impactDamage.GetTotalDamage((ent.Owner, args.Damageable)) > 0)
            return;

        ent.Comp.FrontWheelDamage = 0f;
        ent.Comp.RearWheelDamage = 0f;
    }

    private void OnImpactExamined(Entity<PitbikeImpactComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.FrontWheelDamage >= ent.Comp.WheelDamageLimit)
            args.PushText(Loc.GetString("pitbike-examine-front-wheel-damaged"));

        if (ent.Comp.RearWheelDamage >= ent.Comp.WheelDamageLimit)
            args.PushText(Loc.GetString("pitbike-examine-rear-wheel-damaged"));
    }
}
