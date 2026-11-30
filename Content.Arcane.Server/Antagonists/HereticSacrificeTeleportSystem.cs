using Content.Arcane.Common.Antagonists;
using Content.Server.Respawn;
using Content.Server.Station.Systems;
using Content.Shared.Administration.Systems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Drunk;
using Content.Shared.Jittering;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.Stunnable;
using Content.Medical.Common.Targeting;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Arcane.Server.Antagonists;

public sealed partial class HereticSacrificeTeleportSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private RejuvenateSystem _rejuvenate = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDrunkSystem _drunk = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StutteringSystem _stutter = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SpecialRespawnSystem _respawn = default!;
    [Dependency] private ServerStationSystem _station = default!;

    private const int TileAttempts = 30;

    private static readonly TimeSpan Stun = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan Jitter = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan Stutter = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan Drunk = TimeSpan.FromSeconds(60);

    private static readonly DamageSpecifier Damage = new()
    {
        DamageDict = { ["Heat"] = 200, ["Cellular"] = 70 },
    };

    private static readonly SoundSpecifier DepartureSound = new SoundPathSpecifier("/Audio/Effects/teleport_departure.ogg");
    private static readonly SoundSpecifier ArrivalSound = new SoundPathSpecifier("/Audio/Effects/teleport_arrival.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobStateComponent, PreserveHereticVictimEvent>(OnPreserve);
    }

    private void OnPreserve(Entity<MobStateComponent> ent, ref PreserveHereticVictimEvent args)
    {
        if (!args.Handled)
            args.Handled = TryTeleportVictim(ent);
    }

    public bool TryTeleportVictim(EntityUid victim)
    {
        if (!HasComp<MobStateComponent>(victim) || !TryFindDestination(victim, out var coords))
            return false;

        EnsureComp<HereticSacrificedComponent>(victim);

        _audio.PlayPvs(DepartureSound, victim);
        Teleport(victim, coords);
        _audio.PlayPvs(ArrivalSound, victim);

        _rejuvenate.PerformRejuvenate(victim);
        _damageable.TryChangeDamage(victim, new DamageSpecifier(Damage), true, false, targetPart: TargetBodyPart.All, canMiss: false);

        if (_mind.TryGetMind(victim, out var mindId, out var mind) && mind.VisitingEntity != null)
            _mind.UnVisit(mindId, mind);

        _stun.TryUpdateParalyzeDuration(victim, Stun);
        _jitter.DoJitter(victim, Jitter, true);
        _stutter.DoStutter(victim, Stutter, true);
        _drunk.TryApplyDrunkenness(victim, Drunk);

        _popup.PopupEntity(Loc.GetString("heretic-sacrifice-teleport"), victim, victim, PopupType.LargeCaution);
        return true;
    }

    private bool TryFindDestination(EntityUid victim, out EntityCoordinates coords)
    {
        coords = EntityCoordinates.Invalid;

        var station = _station.GetOwningStation(victim);
        if (station == null)
        {
            var stations = _station.GetStations();
            if (stations.Count == 0)
                return false;

            station = stations[0];
        }

        if (_station.GetLargestGrid(station.Value) is not { } grid || Transform(grid).MapUid is not { } map)
            return false;

        return _respawn.TryFindRandomTile(grid, map, TileAttempts, out coords);
    }

    private void Teleport(EntityUid uid, EntityCoordinates coords)
    {
        if (TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled)
            _buckle.Unbuckle((uid, buckle), null);

        if (TryComp<PullableComponent>(uid, out var pullable) && _pulling.IsPulled(uid, pullable))
            _pulling.TryStopPull(uid, pullable, ignoreGrab: true);

        if (TryComp<PullerComponent>(uid, out var puller) && TryComp<PullableComponent>(puller.Pulling, out var pulled))
            _pulling.TryStopPull(puller.Pulling.Value, pulled, ignoreGrab: true);

        if (_container.TryGetContainingContainer(uid, out var container))
            _container.Remove((uid, Transform(uid), MetaData(uid)), container, force: true, destination: coords);
        else
            _transform.SetCoordinates(uid, coords);
    }
}
