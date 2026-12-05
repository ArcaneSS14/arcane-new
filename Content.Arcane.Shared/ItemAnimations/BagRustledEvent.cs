namespace Content.Arcane.Shared.ItemAnimations;

/// <summary>
/// A transient effect, not persistent state to replay on PVS entry.
/// </summary>
[Serializable, NetSerializable]
public sealed class BagRustledEvent(NetEntity storage, bool removing = false, bool opening = false) : EntityEventArgs
{
    public readonly NetEntity Storage = storage;
    public readonly bool Removing = removing;
    public readonly bool Opening = opening;
}
