using Content.Shared.Roles;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Trauma.Shared.Jobs;

public sealed partial class RoleKnowledgeSpecial : JobSpecial
{
    [DataField] public Dictionary<EntProtoId, int> Skills = new();
    [DataField] public Dictionary<SkillChipDebuffCategory, float> ChipPenaltyImmunity = new();

    public override void AfterEquip(EntityUid mob)
    {
        var knowledge = IoCManager.Resolve<IEntityManager>().System<SharedKnowledgeSystem>();
        knowledge.SetRoleBonuses(mob, Skills, ChipPenaltyImmunity);
    }
}
