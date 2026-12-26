using Robust.Shared.GameObjects;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Goobstation.Server.Supermatter.Systems;

[RegisterComponent]
public sealed partial class SupermatterProjectileComponent : Component
{
    [DataField] public float IntegrityDamage;
    [DataField] public float EnergyDamage;
}
