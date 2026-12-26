using Content.Shared.FixedPoint;

namespace Content.Arcane.Shared.PainFlash;

[RegisterComponent, NetworkedComponent]
public sealed partial class PainFlashComponent : Component;

[Serializable, NetSerializable]
public sealed class PainFlashMessage(NetEntity entity, FixedPoint2 damage) : EntityEventArgs
{
    public NetEntity Entity = entity;
    public FixedPoint2 Damage = damage;
}
