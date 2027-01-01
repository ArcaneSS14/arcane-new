using Robust.Shared.GameObjects;

namespace Content.Server.Veil.Cult;

/// <summary>
/// Tracks temporary pacification applied by a Veil Cult enchantment.
/// </summary>
[RegisterComponent]
public sealed partial class VeilCultTemporaryPacifiedComponent : Component
{
    public bool AddedPacified;
    public int Applications;
}

/// <summary>
/// Tracks temporary freeze applied by a Veil Cult enchantment.
/// </summary>
[RegisterComponent]
public sealed partial class VeilCultTemporaryFrozenComponent : Component
{
    public bool AddedFrozen;
    public int Applications;
}
