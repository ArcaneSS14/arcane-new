using Robust.Shared.GameObjects;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Goobstation.Server.Supermatter.Systems;

// Arcane-Start
[RegisterComponent]
public sealed partial class SupermatterProjectileComponent : Component
{
    [DataField] public float IntegrityDamage;
    [DataField] public float EnergyDamage;
}
// Arcane-End
