using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Arcane.Server.Research;

/// <summary>
/// Old Arcane research-server side effects, independent of the server's research economy.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(PeriodicAnomalySpawnerSystem))]
public sealed partial class PeriodicAnomalySpawnerComponent : Component
{
    [DataField]
    public TimeSpan Interval = TimeSpan.FromMinutes(5);

    [DataField]
    public float Chance = 0.04f;

    [DataField]
    public EntProtoId AnomalySpawnerPrototype = "RandomAnomalySpawner";

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextAttempt;
}
