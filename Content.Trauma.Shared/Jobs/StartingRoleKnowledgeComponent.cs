using Content.Shared.Roles;
using Content.Trauma.Shared.Body.Chips;

namespace Content.Trauma.Shared.Jobs;

[RegisterComponent]
public sealed partial class StartingRoleKnowledgeComponent : Component
{
    [DataField] public ProtoId<JobPrototype>? Job;
    [DataField] public EntProtoId? Neurodock;
    [DataField] public Dictionary<EntProtoId, int>? Skills;
    [DataField] public List<EntProtoId<OrganChipComponent>> Chips = new();
}
