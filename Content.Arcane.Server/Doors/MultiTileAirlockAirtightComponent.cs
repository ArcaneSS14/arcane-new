namespace Content.Arcane.Server.Doors;

/// <summary>
/// Seals the extra tiles of a multi-tile airlock with invisible airtight entities that follow the door's state.
/// Offsets are configured by the prototype in local tile coordinates, before rotation.
/// </summary>
[RegisterComponent]
public sealed partial class MultiTileAirlockAirtightComponent : Component
{
    [DataField(required: true)]
    public List<Vector2i> TileOffsets = new();

    [DataField(required: true)]
    public EntProtoId Phantom;

    [ViewVariables]
    public List<EntityUid> Phantoms = new();
}
