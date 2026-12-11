// Arcane-Start
using Content.Shared.Radio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.Mech;

[Serializable, NetSerializable]
public enum MechRadioCommand : byte
{
    ToggleReceiver,
    ToggleMicrophone,
    SetChannel,
}

[Serializable, NetSerializable]
public sealed class MechRadioCommandMessage : MechEquipmentUiMessage
{
    public readonly MechRadioCommand Command;
    public readonly ProtoId<RadioChannelPrototype>? Channel;

    public MechRadioCommandMessage(NetEntity equipment, MechRadioCommand command, ProtoId<RadioChannelPrototype>? channel = null)
    {
        Equipment = equipment;
        Command = command;
        Channel = channel;
    }
}

[Serializable, NetSerializable]
public sealed class MechRadioUiState(bool receiver, bool microphone, ProtoId<RadioChannelPrototype>? channel,
    ProtoId<RadioChannelPrototype>[] channels) : BoundUserInterfaceState
{
    public readonly bool Receiver = receiver;
    public readonly bool Microphone = microphone;
    public readonly ProtoId<RadioChannelPrototype>? Channel = channel;
    public readonly ProtoId<RadioChannelPrototype>[] Channels = channels;
}
// Arcane-End
