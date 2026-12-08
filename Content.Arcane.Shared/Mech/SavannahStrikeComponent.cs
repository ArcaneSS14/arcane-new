using Content.Shared.Actions;
using Content.Shared.Explosion;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Mech;

public sealed partial class SavannahStrikeActionEvent : WorldTargetActionEvent;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SavannahStrikeComponent : Component
{
    [DataField]
    public EntProtoId ActionPrototype = "ArcaneActionSavannahStrike";

    [DataField]
    public EntProtoId MarkerPrototype = "ArcaneSavannahStrikeMarker";

    [DataField]
    public int MaxMarks = 3;

    [DataField]
    public float Range = 8f;

    [DataField]
    public TimeSpan VolleyWindow = TimeSpan.FromSeconds(6);

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(40);

    public EntityUid? Action;
    public EntityUid? VolleyGrid;
    public readonly HashSet<Vector2i> Marks = new();

    [AutoPausedField]
    public TimeSpan VolleyEndsAt;

    [AutoPausedField]
    public TimeSpan ReadyAt;
}

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SavannahStrikeMarkerComponent : Component
{
    [DataField]
    public TimeSpan Warning = TimeSpan.FromSeconds(2);

    [DataField]
    public ProtoId<ExplosionPrototype> ExplosionType = "Default";

    [DataField]
    public float Intensity = 18;

    public EntityUid? Launcher;
    public EntityUid Grid;
    public Vector2i Tile;

    [AutoPausedField]
    public TimeSpan ImpactAt;
}
