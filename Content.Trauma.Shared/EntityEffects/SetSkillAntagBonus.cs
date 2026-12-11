using Content.Shared.Body;
using Content.Shared.EntityEffects;
using Content.Trauma.Shared.Knowledge.Systems;

namespace Content.Trauma.Shared.EntityEffects;

public sealed partial class SetSkillAntagBonus : EntityEffectBase<SetSkillAntagBonus>
{
    [DataField(required: true)] public int Bonus;
}

public sealed partial class SetSkillAntagBonusSystem : EntityEffectSystem<BodyComponent, SetSkillAntagBonus>
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    private static readonly EntProtoId[] Skills =
        ["ShootingKnowledge", "ThrowingKnowledge", "MeleeKnowledge", "MeleeWeaponKnowledge",
        "KnowledgeWeaponsShield", "SurgeryKnowledge", "FirstAidKnowledge", "EngineeringKnowledge"];

    protected override void Effect(Entity<BodyComponent> ent, ref EntityEffectEvent<SetSkillAntagBonus> args)
    {
        var bonuses = new Dictionary<EntProtoId, int>(Skills.Length);
        foreach (var id in Skills)
            bonuses.Add(id, args.Effect.Bonus);
        _knowledge.SetAntagBonuses(ent, bonuses);
    }
}
