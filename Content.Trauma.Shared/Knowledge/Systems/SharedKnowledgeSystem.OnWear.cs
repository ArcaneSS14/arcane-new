// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body;
using Content.Shared.Clothing;
using Content.Shared.EntityConditions;
using Content.Shared.Examine;
using Content.Shared.Implants;
using Content.Trauma.Common.Silicons.Borgs;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Knowledge.Components;
using Content.Trauma.Shared.MartialArts.Components;
// Arcane-Start
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Language.Components;
using Content.Trauma.Shared.Silicons.Borgs;
// Arcane-End

namespace Content.Trauma.Shared.Knowledge.Systems;

public abstract partial class SharedKnowledgeSystem
{
    [Dependency] private SharedEntityConditionsSystem _conditions = default!;
    [Dependency] private BorgBrainRelaySystem _borgBrainRelay = default!; // Arcane

    private void InitializeOnWear()
    {
        SubscribeLocalEvent<ModifyKnowledgeGrantComponent, MapInitEvent>(OnModifyGrantMapInit,
            after: [ typeof(InitialBodySystem) ]); // TODO: move this to a partial of KnowledgeGrantSystem bruh...
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<KnowledgeGrantOnWearComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !ent.Comp.Examinable)
            return;

        using (args.PushGroup(nameof(KnowledgeGrantOnWearComponent)))
        {
            args.PushMarkup("This offsets these skills when used:");
            foreach (var (skill, level) in ent.Comp.Skills)
            {
                var color = level < 0
                    ? "red"
                    : "green";
                var name = ProtoMan.Index(skill).Name;
                args.PushMarkup($"- [color={color}]{level}[/color] [bold]{name}[/bold]");
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnGrantKnowledgeOrgan(Entity<KnowledgeGrantOnWearComponent> ent, ref OrganGotInsertedEvent args)
        => ApplyKnowledgeModifiers(args.Target, ent);

    [SubscribeLocalEvent]
    private void OnRemoveKnowledgeOrgan(Entity<KnowledgeGrantOnWearComponent> ent, ref OrganGotRemovedEvent args)
        => RemoveKnowledgeModifiers(args.Target, ent);

    [SubscribeLocalEvent]
    private void OnGrantKnowledgeWear(Entity<KnowledgeGrantOnWearComponent> ent, ref ClothingGotEquippedEvent args)
        => ApplyKnowledgeModifiers(args.Wearer, ent);

    [SubscribeLocalEvent]
    private void OnRemoveKnowledgeWear(Entity<KnowledgeGrantOnWearComponent> ent, ref ClothingGotUnequippedEvent args)
        => RemoveKnowledgeModifiers(args.Wearer, ent);

    [SubscribeLocalEvent]
    private void OnBrainInsertedIntoBorg(Entity<KnowledgeGrantOnWearComponent> ent, ref BrainInsertedIntoBorgEvent args)
    // Arcane-Edit-Start
    {
        if (_borgBrainRelay.ResolveBrain(args.Brain) is { } brain)
        {
            ApplyKnowledgeModifiers(brain, ent);
            SetBorgSkills(brain, ent.Comp.UsesBorgSkills, ent.Comp.BorgCoreSkill);
        }
        RefreshBorgLanguages(ent.Owner);
    }
    // Arcane-Edit-End

    [SubscribeLocalEvent]
    private void OnBrainRemovedFromBorg(Entity<KnowledgeGrantOnWearComponent> ent, ref BrainRemovedFromBorgEvent args)
    // Arcane-Edit-Start
    {
        if (_borgBrainRelay.ResolveBrain(args.Brain) is { } brain)
        {
            SetBorgSkills(brain, false, null);
            RemoveKnowledgeModifiers(brain, ent);
            RefreshBorgLanguages(brain);
        }
        RefreshBorgLanguages(ent.Owner);
    }
    // Arcane-Edit-End

    [SubscribeLocalEvent]
    private void OnImplantImplanted(Entity<KnowledgeGrantOnWearComponent> ent, ref ImplantImplantedEvent args)
        => ApplyKnowledgeModifiers(args.Implanted, ent);

    [SubscribeLocalEvent]
    private void OnImplantRemoved(Entity<KnowledgeGrantOnWearComponent> ent, ref ImplantRemovedEvent args)
        => RemoveKnowledgeModifiers(args.Implanted, ent);

    // Arcane-Edit-Start: Both container and organ events recalculate the body instead of subtracting a previous contribution.
    [SubscribeLocalEvent]
    private void OnGrantKnowledgeChip(Entity<KnowledgeGrantOnWearComponent> ent, ref OrganChipInsertedEvent args)
    {
        if (args.Body is { } body)
            RecomputeChipModifiers(body);
    }

    [SubscribeLocalEvent]
    private void OnRemoveKnowledgeChip(Entity<KnowledgeGrantOnWearComponent> ent, ref OrganChipRemovedEvent args)
    {
        if (args.Body is { } body)
            RecomputeChipModifiers(body);
    }
    // Arcane-Edit-End

    private void OnModifyGrantMapInit(Entity<ModifyKnowledgeGrantComponent> ent, ref MapInitEvent args)
    {
        AddGrantedSkills(ent.Owner, user: ent.Owner, ent.Comp.Skills);
        // Arcane-Start: Switching chassis specialties replaces the selected core skill.
        if (ent.Comp.BorgCoreSkill is { } core && TryComp<KnowledgeGrantOnWearComponent>(ent, out var grant))
        {
            grant.BorgCoreSkill = core;
            DirtyField(ent, grant, nameof(KnowledgeGrantOnWearComponent.BorgCoreSkill));
            var brain = GetContainer(ent);
            if (grant.Applied && brain is { } current)
                SetBorgSkills(current, grant.UsesBorgSkills, core);
        }
        // Arcane-End
        RemComp(ent, ent.Comp);
    }

    private void ApplyKnowledgeModifiers(EntityUid wearer, Entity<KnowledgeGrantOnWearComponent> ent)
    {
        ent.Comp.Applied = _conditions.TryConditions(wearer, ent.Comp.Conditions);
        DirtyField(ent, ent.Comp, nameof(KnowledgeGrantOnWearComponent.Applied));
        if (!ent.Comp.Applied || GetContainer(wearer) is not { } brain)
            return;

        // Handle Skills (Temporary Levels)
        foreach (var (id, level) in ent.Comp.Skills)
        {
            if (EnsureKnowledge(brain, id, popup: false, bonusOnly: true) is { } unit) // Arcane-Edit: normal skill > temporary source
            {
                unit.Comp.EquipmentLevel += level; // Arcane-Edit: shared temporary sum > equipment only
                Dirty(unit);
            }
        }

        // Handle Experience
        // FIXME: it should be a separate thing since this gives you the skill for free
        /*foreach (var (id, xp) in ent.Comp.Experience)
        {
            if (GetKnowledge(brain, id) is {} unit)
            {
                unit.Comp.BonusExperience += xp;
                Dirty(unit);
            }
        }*/

        // Handle Blocks
        foreach (var id in ent.Comp.Blocked.Keys)
        {
            if (GetKnowledge(brain, id) is { } unit && TryComp<MartialArtsKnowledgeComponent>(unit, out var martial))
            {
                martial.TemporaryBlockedCounter++;
                martial.Blocked = true;
                Dirty(unit, martial);
            }
        }
        RefreshEquipmentLanguages(brain); // Arcane
    }

    private void RemoveKnowledgeModifiers(EntityUid wearer, Entity<KnowledgeGrantOnWearComponent> ent)
    {
        if (TerminatingOrDeleted(wearer) || !ent.Comp.Applied || GetContainer(wearer) is not { } brain)
            return;

        ent.Comp.Applied = false;
        DirtyField(ent, ent.Comp, nameof(KnowledgeGrantOnWearComponent.Applied));

        // Remove Skills
        foreach (var (id, level) in ent.Comp.Skills)
        {
            if (GetKnowledge(brain, id) is not { } unit)
                continue;

            // Arcane-Edit-Start: Leave other sources undisturbed and retain learned units at effective level zero.
            unit.Comp.EquipmentLevel -= level;
            RemoveEmptyBonusUnit(brain, id, unit);
            // Arcane-Edit-End
        }

        // Remove Experience
        /*foreach (var (id, xp) in ent.Comp.Experience)
        {
            if (GetKnowledge(brain, id) is not {} unit)
                continue;

            unit.Comp.BonusExperience -= xp;

            if (unit.Comp.Level <= 0 && unit.Comp.BonusExperience <= 0)
                RemoveKnowledge(brain, id);
            else
                Dirty(unit);
        }*/

        // Remove Blocks
        foreach (var id in ent.Comp.Blocked.Keys)
        {
            if (GetKnowledge(brain, id) is { } unit && TryComp<MartialArtsKnowledgeComponent>(unit, out var martial))
            {
                martial.Blocked = --martial.TemporaryBlockedCounter == 0;
                Dirty(unit, martial);
            }
        }
        RefreshEquipmentLanguages(brain); // Arcane
    }

    /// <summary>
    /// One-time adjustment to skills.
    /// Stores the new skills but also adds them to the current user.
    /// </summary>
    public void AddGrantedSkills(Entity<KnowledgeGrantOnWearComponent?> ent, EntityUid user, Dictionary<EntProtoId, int> skills)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        foreach (var (id, level) in skills)
        {
            ent.Comp.Skills[id] = ent.Comp.Skills.GetValueOrDefault(id) + level;
        }
        DirtyField(ent, ent.Comp, nameof(KnowledgeGrantOnWearComponent.Skills));

        // adjust immediately if it was applied already, if it wasn't applied it will be handled later
        if (!ent.Comp.Applied || GetContainer(user) is not { } brain)
            return;

        foreach (var (id, level) in skills)
        {
            if (EnsureKnowledge(brain, id, popup: false, bonusOnly: true) is { } unit) // Arcane-Edit: normal skill > temporary source
            {
                unit.Comp.EquipmentLevel += level; // Arcane-Edit: shared temporary sum > equipment only
                Dirty(unit);
            }
        }
    }
    // Arcane-Start
    private void RefreshEquipmentLanguages(Entity<KnowledgeContainerComponent> brain)
    {
        if (brain.Comp.Holder is { } holder && TryComp<LanguageSpeakerComponent>(holder, out var speaker))
            UpdateEntityLanguages((holder, speaker));
    }
    // Arcane-End
}
