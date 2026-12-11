using Content.Shared.Roles;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Trauma.Shared.Jobs;

public sealed partial class RoleKnowledgeSpecial : JobSpecial
{
    [DataField] public Dictionary<EntProtoId, int> Skills = new();
    [DataField] public Dictionary<SkillChipDebuffCategory, float> ChipPenaltyImmunity = new();

    [DataField] public EntProtoId? Neurodock;

    public override void AfterEquip(EntityUid mob)
    {
        var entities = IoCManager.Resolve<IEntityManager>();
        if (Neurodock is { } dock)
            entities.System<OrganChipSystem>().SetStartingNeurodock(mob, dock);
        var knowledge = entities.System<SharedKnowledgeSystem>();
        knowledge.SetRoleBonuses(mob, Skills, ChipPenaltyImmunity);
    }
}
