using Content.Shared.Radio;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Mech;

[RegisterComponent]
public sealed partial class MechRadioComponent : Component
{
    [DataField]
    public bool Receive = true;

    [DataField]
    public bool Broadcast;

    [DataField]
    public ProtoId<RadioChannelPrototype>? Channel;
}
