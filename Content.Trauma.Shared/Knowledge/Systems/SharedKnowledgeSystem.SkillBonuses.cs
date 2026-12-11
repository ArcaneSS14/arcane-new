using System.Linq;
using Content.Medical.Common.Body;
using Content.Shared.Body;
using Content.Shared.Emp;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Language.Components;
using Content.Trauma.Common.Wizard;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Knowledge.Components;
using Content.Trauma.Shared.Wizard;

namespace Content.Trauma.Shared.Knowledge.Systems;

public abstract partial class SharedKnowledgeSystem
{
    [Dependency] private BodySystem _skillBody = default!;

    private void InitializeSkillBonuses()
    {
        SubscribeLocalEvent<AfterMindSwappedEvent>(OnKnowledgeMindSwap, after: [typeof(SharedWizardSystem)]);
        SubscribeLocalEvent<KnowledgeHolderComponent, BodyInitEvent>(OnSkillBodyInit);
    }

    private void OnSkillBodyInit(Entity<KnowledgeHolderComponent> ent, ref BodyInitEvent args)
        => RecomputeChipModifiers(ent);

    public override void ClearRoleBonuses(EntityUid body)
        => SetRoleBonuses(body, new Dictionary<EntProtoId, int>(), new Dictionary<SkillChipDebuffCategory, float>());

    public void SetRoleBonuses(EntityUid body, IReadOnlyDictionary<EntProtoId, int> bonuses,
        IReadOnlyDictionary<SkillChipDebuffCategory, float> resistances)
    {
        if (!_net.IsServer || _timing.ApplyingState || GetContainer(body) is not { } brain)
            return;

        brain.Comp.RoleBonuses = new(bonuses);
        brain.Comp.ChipDebuffResistances = new(resistances);
        DirtyField(brain, brain.Comp, nameof(KnowledgeContainerComponent.RoleBonuses));
        DirtyField(brain, brain.Comp, nameof(KnowledgeContainerComponent.ChipDebuffResistances));
        RecomputeChipModifiers(body);
    }

    public void SetAntagBonuses(EntityUid body, IReadOnlyDictionary<EntProtoId, int> bonuses)
    {
        if (!_net.IsServer || _timing.ApplyingState || GetContainer(body) is not { } brain)
            return;

        brain.Comp.AntagBonuses = new(bonuses);
        DirtyField(brain, brain.Comp, nameof(KnowledgeContainerComponent.AntagBonuses));
        RecomputeChipModifiers(body);
    }

    public void RecomputeChipModifiers(EntityUid body)
    {
        if (!_net.IsServer || _timing.ApplyingState || TerminatingOrDeleted(body) || GetContainer(body) is not { } brain)
            return;

        var positive = new Dictionary<EntProtoId, int>();
        var penalties = new Dictionary<(EntProtoId Skill, SkillChipDebuffCategory Category), int>();
        foreach (var organ in _skillBody.EnumerateOrgans<OrganChipContainerComponent>(body))
        {
            // The component is still queryable during its shutdown event.
            if ((TryComp<EmpDisabledComponent>(organ, out var disabled) && disabled.LifeStage < ComponentLifeStage.Stopping)
                || organ.Comp2.Container == null)
                continue;

            foreach (var chip in organ.Comp2.Container.ContainedEntities)
            {
                if (!TryComp<KnowledgeGrantOnWearComponent>(chip, out var grant) ||
                    !_conditions.TryConditions(body, grant.Conditions))
                    continue;

                foreach (var (skill, level) in grant.Skills)
                {
                    if (level > 0)
                        positive[skill] = Math.Max(positive.GetValueOrDefault(skill), level);
                    else if (level < 0)
                    {
                        var key = (skill, grant.ChipDebuffCategory);
                        penalties[key] = penalties.GetValueOrDefault(key) + level;
                    }
                }
            }
        }

        foreach (var (key, raw) in penalties)
        {
            var resistance = key.Category == SkillChipDebuffCategory.None
                ? 0f
                : brain.Comp.ChipDebuffResistances.GetValueOrDefault(key.Category);
            positive[key.Skill] = positive.GetValueOrDefault(key.Skill) + ApplyChipResistance(raw, resistance);
        }

        SyncSkillBonuses(brain, positive);
    }

    public static int ApplyChipResistance(int raw, float resistance)
        => -(int) MathF.Ceiling(Math.Abs((float) raw) * (1f - Math.Clamp(resistance, 0f, 1f)));

    private void SyncSkillBonuses(Entity<KnowledgeContainerComponent> brain, Dictionary<EntProtoId, int> chips)
    {
        if (!_net.IsServer || _timing.ApplyingState)
            return;

        var ids = new HashSet<EntProtoId>(brain.Comp.KnowledgeDict.Keys);
        ids.UnionWith(chips.Keys);
        ids.UnionWith(brain.Comp.RoleBonuses.Keys);
        ids.UnionWith(brain.Comp.AntagBonuses.Keys);

        foreach (var id in ids)
        {
            var chip = chips.GetValueOrDefault(id);
            var role = brain.Comp.RoleBonuses.GetValueOrDefault(id);
            var antag = brain.Comp.AntagBonuses.GetValueOrDefault(id);
            var unit = GetKnowledge(brain, id);
            if (unit == null && (chip != 0 || role != 0 || antag != 0))
                unit = EnsureKnowledge(brain, id, popup: false, bonusOnly: true);

            if (unit is not { } skill)
                continue;

            skill.Comp.TemporaryLevel = _langQuery.HasComp(skill) ? Math.Max(0, chip - skill.Comp.LearnedLevel) : chip;
            skill.Comp.RoleLevel = role;
            skill.Comp.AntagLevel = antag;
            RemoveEmptyBonusUnit(brain, id, skill);
        }

        if (brain.Comp.Holder is not { } holder)
            return;

        if (TryComp<LanguageSpeakerComponent>(holder, out var speaker))
            UpdateEntityLanguages((holder, speaker));

        var update = new UpdateExperienceEvent();
        RaiseLocalEvent(holder, ref update);
    }

    internal void RemoveEmptyBonusUnit(Entity<KnowledgeContainerComponent> brain, EntProtoId id, Entity<KnowledgeComponent> unit)
    {
        if (unit.Comp.BonusOnly && unit.Comp.LearnedLevel == 0 && unit.Comp.Experience == 0 &&
            unit.Comp.RoleLevel == 0 && unit.Comp.AntagLevel == 0 && unit.Comp.TemporaryLevel == 0 && unit.Comp.EquipmentLevel == 0 && unit.Comp.BorgLevel == null)
        {
            RemoveKnowledge(brain, id, force: true);
        }
        else
        {
            Dirty(unit);
        }
    }

    private void DirtySkillBonusSlots(Entity<KnowledgeContainerComponent> brain)
    {
        DirtyField(brain, brain.Comp, nameof(KnowledgeContainerComponent.RoleBonuses));
        DirtyField(brain, brain.Comp, nameof(KnowledgeContainerComponent.AntagBonuses));
        DirtyField(brain, brain.Comp, nameof(KnowledgeContainerComponent.ChipDebuffResistances));
    }

    private static readonly EntProtoId[] BorgSkills =
        ["ShootingKnowledge", "ThrowingKnowledge", "MeleeKnowledge", "MeleeWeaponKnowledge",
        "KnowledgeWeaponsShield", "SurgeryKnowledge", "FirstAidKnowledge", "EngineeringKnowledge"];

    private void SetBorgSkills(EntityUid entity, bool active, EntProtoId? core)
    {
        if (!_net.IsServer || _timing.ApplyingState || GetContainer(entity) is not { } brain)
            return;

        foreach (var id in BorgSkills)
        {
            var unit = active ? EnsureKnowledge(brain, id, popup: false, bonusOnly: true) : GetKnowledge(brain, id);
            if (unit is not { } skill)
                continue;

            skill.Comp.BorgLevel = active ? id == core ? SkillProgression.MaxSkillLevel : SkillProgression.NeutralSkillLevel : null;
            RemoveEmptyBonusUnit(brain, id, skill);
        }
    }

    private readonly record struct LearnedSkill(int Level, int Experience, TimeSpan Cooldown);

    private Dictionary<EntProtoId, LearnedSkill> CaptureLearning(Entity<KnowledgeContainerComponent> brain)
    {
        var learned = new Dictionary<EntProtoId, LearnedSkill>();
        foreach (var (id, uid) in brain.Comp.KnowledgeDict)
        {
            if (_query.TryComp(uid, out var unit) && !unit.BonusOnly)
                learned.Add(id, new LearnedSkill(unit.LearnedLevel, unit.Experience, unit.TimeToNextExperience));
        }
        return learned;
    }

    private void ApplyLearning(Entity<KnowledgeContainerComponent> brain, Dictionary<EntProtoId, LearnedSkill> learned)
    {
        foreach (var (id, uid) in brain.Comp.KnowledgeDict.ToArray())
        {
            if (learned.ContainsKey(id) || !_query.TryComp(uid, out var unit))
                continue;

            unit.BonusOnly = true;
            unit.LearnedLevel = 0;
            unit.Experience = 0;
            unit.TimeToNextExperience = TimeSpan.Zero;
            RemoveEmptyBonusUnit(brain, id, (uid, unit));
        }

        foreach (var (id, state) in learned)
        {
            if (EnsureKnowledge(brain, id, popup: false) is not { } unit)
                continue;

            unit.Comp.LearnedLevel = state.Level;
            unit.Comp.Experience = state.Experience;
            unit.Comp.TimeToNextExperience = state.Cooldown;
            Dirty(unit);
        }
    }

    private void OnKnowledgeMindSwap(ref AfterMindSwappedEvent args)
    {
        if (!_net.IsServer || _timing.ApplyingState ||
            GetContainer(args.Performer) is not { } performer || GetContainer(args.Target) is not { } target ||
            performer.Owner == target.Owner)
            return;

        var performerLearning = CaptureLearning(performer);
        var targetLearning = CaptureLearning(target);
        (performer.Comp.RoleBonuses, target.Comp.RoleBonuses) = (target.Comp.RoleBonuses, performer.Comp.RoleBonuses);
        (performer.Comp.AntagBonuses, target.Comp.AntagBonuses) = (target.Comp.AntagBonuses, performer.Comp.AntagBonuses);
        (performer.Comp.ChipDebuffResistances, target.Comp.ChipDebuffResistances)
            = (target.Comp.ChipDebuffResistances, performer.Comp.ChipDebuffResistances);

        DirtySkillBonusSlots(performer);
        DirtySkillBonusSlots(target);
        ApplyLearning(performer, targetLearning);
        ApplyLearning(target, performerLearning);
        RecomputeChipModifiers(args.Performer);
        RecomputeChipModifiers(args.Target);
    }
}
