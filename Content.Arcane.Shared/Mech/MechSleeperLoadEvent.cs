using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.Mech;

[Serializable, NetSerializable]
public sealed partial class MechSleeperLoadEvent : SimpleDoAfterEvent;
