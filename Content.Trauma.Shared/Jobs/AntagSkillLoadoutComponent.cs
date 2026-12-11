using Content.Trauma.Common.Knowledge;
using Content.Trauma.Shared.Body.Chips;

namespace Content.Trauma.Shared.Jobs;

[RegisterComponent]
public sealed partial class AntagSkillLoadoutComponent : Component
{
    [DataField] public Dictionary<EntProtoId, int> Bonuses = new();
    [DataField] public Dictionary<EntProtoId, int>? RoleBonuses;
    [DataField] public Dictionary<SkillChipDebuffCategory, float> ChipPenaltyImmunity = new();
    [DataField] public List<EntProtoId<OrganChipComponent>> Chips = new();
    [DataField] public EntProtoId? Neurodock;

    public bool AppliedStartingChips;
}
