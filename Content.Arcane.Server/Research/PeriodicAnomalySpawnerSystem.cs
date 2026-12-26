using Content.Server.Anomaly;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Research;

public sealed partial class PeriodicAnomalySpawnerSystem : EntitySystem
{
    [Dependency] private AnomalySystem _anomalies = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PeriodicAnomalySpawnerComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<PeriodicAnomalySpawnerComponent> ent, ref MapInitEvent args)
        => ent.Comp.NextAttempt = _timing.CurTime + ent.Comp.Interval;

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        if (now < _nextCheck)
            return;
        _nextCheck = now + TimeSpan.FromSeconds(1);

        var query = EntityQueryEnumerator<PeriodicAnomalySpawnerComponent, TransformComponent>();
        while (query.MoveNext(out _, out var spawner, out var transform))
        {
            if (now < spawner.NextAttempt)
                continue;

            spawner.NextAttempt = now + spawner.Interval;
            if (transform.Anchored && transform.GridUid is { } grid && _random.Prob(spawner.Chance))
                _anomalies.SpawnOnRandomGridLocation(grid, spawner.AnomalySpawnerPrototype);
        }
    }
}
