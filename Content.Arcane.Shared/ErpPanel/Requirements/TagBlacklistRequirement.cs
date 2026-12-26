using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.ErpPanel.Requirements;

[Serializable, NetSerializable]
public sealed partial class TagBlacklistRequirement : InvertableErpRequirement
{
    [DataField(required: true)] public HashSet<ProtoId<TagPrototype>> Tags = [];

    public override bool IsAvailable(EntityUid uid, IEntityManager entityManager)
    {
        var hasAny = entityManager.System<TagSystem>().HasAnyTag(uid, Tags);
        return Inverted ? hasAny : !hasAny;
    }
}
