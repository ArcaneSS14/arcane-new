using Content.Shared.RCD;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Arcane.Mech;

[Serializable, NetSerializable]
public enum MountedRcdUiKey : byte
{
    Blueprints,
}

[Serializable, NetSerializable]
public enum MountedRcdControl : byte
{
    OpenBlueprints,
    Rotate,
}

[Serializable, NetSerializable]
public sealed class MountedRcdControlMessage(NetEntity module, MountedRcdControl control) : BoundUserInterfaceMessage
{
    public readonly NetEntity Module = module;
    public readonly MountedRcdControl Control = control;
}

[Serializable, NetSerializable]
public sealed class MountedRcdBlueprintMessage(NetEntity module, ProtoId<RCDPrototype> prototype) : BoundUserInterfaceMessage
{
    public readonly NetEntity Module = module;
    public readonly ProtoId<RCDPrototype> Prototype = prototype;
}
