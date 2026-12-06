using Content.Arcane.Server.Teleportation;
using Content.Medical.Common.Body;
using Content.Medical.Common.Targeting;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Medical.SuitSensors;
using Content.Shared.Atmos;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Medical.SuitSensors;
using Content.Shared.Station.Systems;
using Content.Trauma.Shared.Areas;
using Content.Trauma.Shared.Teleportation;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Random;

namespace Content.Trauma.Server.Heretic.Systems;

public sealed partial class HereticRitualSystem
{
    [Dependency] private AreaSystem _areas = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private CommonBodyPartSystem _bodyParts = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private ScramImplantSystem _scram = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private SuitSensorSystem _sensors = default!;
    [Dependency] private TeleportSystem _teleport = default!;
    [Dependency] private SharedTransformSystem _sacrificeTransform = default!;

    private static readonly ProtoId<DamageTypePrototype> Cellular = "Cellular";
    private static readonly ProtoId<DamageGroupPrototype> Genetic = "Genetic";
    private static readonly SoundSpecifier Arrival = new SoundPathSpecifier("/Audio/Effects/teleport_arrival.ogg");
    private static readonly SoundSpecifier Departure = new SoundPathSpecifier("/Audio/Effects/teleport_departure.ogg");

    protected override void RelocateSacrifice(EntityUid victim, HashSet<EntProtoId> areas)
    {
        if (!TryTeleportToSacrificeArea(victim, areas))
            _scram.TryEscapeTeleport(victim, Arrival, exhaustiveSearch: true);

        _sensors.SetAllSensors(victim, SuitSensorMode.SensorCords);
        _damageable.TryChangeDamage(victim, new DamageSpecifier { DamageDict = { ["Heat"] = _rand.Next(50, 201) } },
            ignoreResistances: true, targetPart: TargetBodyPart.All, canMiss: false);

        if (!_rand.Prob(0.5f))
            return;

        _damageable.GetDamagePerGroup(victim).TryGetValue(Genetic, out var existing);
        var genetic = FixedPoint2.Min(_rand.Next(25, 126), _rand.Next(140, 171) - existing);
        if (genetic <= FixedPoint2.Zero)
            return;

        // Apply directly to a vital part so global damage scaling cannot breach the cap.
        var torsos = _bodyParts.GetBodyParts(victim, BodyPartType.Torso);
        if (torsos.Count > 0)
            _damageable.TryChangeDamage(torsos[0], new DamageSpecifier { DamageDict = { [Cellular] = genetic } },
                ignoreResistances: true, ignoreGlobalModifiers: true);
    }

    private bool TryTeleportToSacrificeArea(EntityUid victim, HashSet<EntProtoId> areas)
    {
        if (_station.GetOwningStation(victim) is not { } station ||
            _station.GetLargestGrid(station) is not { } grid || !_teleport.CanTeleport(victim, predicted: false) ||
            _containers.IsEntityInContainer(victim))
            return false;

        var origin = Transform(victim).Coordinates;
        var candidates = new List<Entity<TransformComponent>>();
        _areas.AddOpenAreas(Transform(grid).MapID, candidates, area =>
            area.Comp.GridUid == grid &&
            MetaData(area).EntityPrototype is { } prototype &&
            areas.Contains(prototype.ID) &&
            !_sacrificeTransform.InRange(origin, area.Comp.Coordinates, 1f) &&
            HasBreathableAir(area));

        if (candidates.Count == 0)
            return false;

        _buckle.Unbuckle(victim, null);
        return _teleport.Teleport(victim, _rand.Pick(candidates).Comp.Coordinates, Arrival, Departure, predicted: false);
    }

    private bool HasBreathableAir(Entity<TransformComponent> area)
    {
        var air = _atmosphere.GetTileMixture(area.AsNullable());
        return air != null && _atmosphere.IsMixtureProbablySafe(air) &&
               air[(int) Gas.Oxygen] / air.TotalMoles * air.Pressure >= 16f;
    }
}
