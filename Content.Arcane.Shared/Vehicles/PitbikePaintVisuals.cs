using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.Vehicles;

[Serializable, NetSerializable]
public enum PitbikePaintVisuals : byte
{
    Color,
}

[Serializable, NetSerializable]
public sealed partial class PitbikePaintDoAfterEvent : DoAfterEvent
{
    [DataField]
    public Color Color;

    public PitbikePaintDoAfterEvent(Color color)
    {
        Color = color;
    }

    public override DoAfterEvent Clone() => new PitbikePaintDoAfterEvent(Color);
}
