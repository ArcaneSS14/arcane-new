using Content.Shared.Construction;
using JetBrains.Annotations;

namespace Content.Arcane.Shared.Construction;

/// <summary>
/// Selects a construction replacement from the current entity's prototype, with a default for other entities.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class PrototypeMappedNodeEntity : IGraphNodeEntity
{
    [DataField(required: true)]
    public EntProtoId Fallback;

    [DataField(required: true)]
    public Dictionary<EntProtoId, EntProtoId> Replacements = new();

    public string? GetId(EntityUid? uid, EntityUid? userUid, GraphNodeEntityArgs args)
    {
        if (uid is { } entity
            && args.EntityManager.GetComponent<MetaDataComponent>(entity).EntityPrototype is { } prototype
            && Replacements.TryGetValue(prototype.ID, out var replacement))
            return replacement;

        return Fallback;
    }
}
