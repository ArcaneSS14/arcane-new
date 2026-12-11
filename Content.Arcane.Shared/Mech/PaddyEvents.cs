using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.Mech;

[Serializable, NetSerializable]
public sealed partial class PaddyCaptureEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class PaddyBreakoutEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class PaddyConversionEvent : SimpleDoAfterEvent;
