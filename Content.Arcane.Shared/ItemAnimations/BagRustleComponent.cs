namespace Content.Arcane.Shared.ItemAnimations;

/// <summary>
/// Enables transient visual feedback for wearable storage.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BagRustleComponent : Component
{
    /// <summary>
    /// Allows the short insertion effect for worn holders such as holsters.
    /// </summary>
    [DataField]
    public bool AnimateCarriedInsertion;
}
