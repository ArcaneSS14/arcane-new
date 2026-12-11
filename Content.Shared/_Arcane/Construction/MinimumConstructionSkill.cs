using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared.Construction;

[DataDefinition]
public sealed partial class MinimumConstructionSkill
{
    [DataField(required: true)] public EntProtoId Skill;
    [DataField(required: true)] public int Level;

    public bool IsMet(CommonKnowledgeSystem knowledge, EntityUid user)
        => !knowledge.ActiveSkills || (knowledge.GetKnowledge(user, Skill)?.Comp.NetLevel ?? 0) >= Level;

    public static readonly EntProtoId Engineering = "EngineeringKnowledge";

    public static float EngineeringDelay(CommonKnowledgeSystem knowledge, EntityUid user)
        => knowledge.ActiveSkills ? SkillProgression.Delay(knowledge.GetKnowledge(user, Engineering)?.Comp.NetLevel ?? 0) : 1f;
}
