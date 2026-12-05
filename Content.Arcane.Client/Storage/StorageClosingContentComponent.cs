namespace Content.Arcane.Client.Storage;

/// <summary>
/// A non-interactive copy of an already visible entity, masked by its closing storage.
/// </summary>
[RegisterComponent, Access(typeof(StorageAnimationSystem))]
public sealed partial class StorageClosingContentComponent : Component
{
    public EntityUid Storage;
    public Matrix3x2? MaskTransform;
}
