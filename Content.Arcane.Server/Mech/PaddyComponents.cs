using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Mech;

[RegisterComponent]
public sealed partial class PaddyMechComponent : Component;

[RegisterComponent]
public sealed partial class PaddyClawComponent : Component
{
    [DataField]
    public int Capacity = 4;

    [DataField]
    public TimeSpan CaptureTime = TimeSpan.FromSeconds(2.5);

    [DataField]
    public TimeSpan BreakoutTime = TimeSpan.FromMinutes(1);

    [DataField]
    public FixedPoint2 CaptureEnergy = 30;

    [DataField]
    public SoundSpecifier CaptureSound = new SoundPathSpecifier("/Audio/Mecha/sound_mecha_hydraulic.ogg");

    public Container HoldingCell = default!;
    public DoAfterId? Capture;
    public DoAfterId? Breakout;
}

[RegisterComponent]
public sealed partial class PaddyConversionKitComponent : Component
{
    [DataField(required: true)]
    public HashSet<EntProtoId> Sources = new();

    [DataField(required: true)]
    public EntProtoId Result;

    [DataField]
    public TimeSpan ConversionTime = TimeSpan.FromSeconds(5);
}
