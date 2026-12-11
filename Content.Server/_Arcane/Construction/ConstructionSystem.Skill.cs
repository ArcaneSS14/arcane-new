using Content.Shared.Construction;
using Content.Shared.Popups;
using Content.Trauma.Common.Knowledge.Systems;

namespace Content.Server.Construction;

public sealed partial class ConstructionSystem
{
    [Dependency] private CommonKnowledgeSystem _constructionKnowledge = default!;

    private bool MeetsConstructionSkill(ConstructionGraphEdge edge, EntityUid? user, bool showFailure = false)
    {
        if (edge.SkillRequirement is not { } requirement || !_constructionKnowledge.ActiveSkills)
            return true;
        if (user is not { } actor)
            return false;
        if (requirement.IsMet(_constructionKnowledge, actor))
            return true;

        if (showFailure)
            _popup.PopupEntity(Loc.GetString("arcane-construction-skill-required",
                ("skill", ProtoMan.Index(requirement.Skill).Name), ("level", requirement.Level)),
                actor, actor, PopupType.SmallCaution);
        return false;
    }

    private float ConstructionSkillDelay(EntityUid user)
        => MinimumConstructionSkill.EngineeringDelay(_constructionKnowledge, user);
}
