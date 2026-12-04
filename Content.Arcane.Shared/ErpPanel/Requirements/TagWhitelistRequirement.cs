using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Arcane.Shared.ErpPanel.Requirements;

[Serializable, NetSerializable]
public sealed partial class TagWhitelistRequirement : InvertableErpRequirement
{
    [DataField(required: true)] public HashSet<ProtoId<TagPrototype>> Tags = [];

    public override bool IsAvailable(EntityUid uid, IEntityManager entityManager)
    {
        var tags = entityManager.System<TagSystem>();
        var matches = true;
        foreach (var tag in Tags)
        {
            if (!tags.HasTag(uid, tag))
            {
                matches = false;
                break;
            }
        }
        return Inverted ? !matches : matches;
    }
}
