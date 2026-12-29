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
using Content.Shared.Implants.Components;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Silicons.Borgs;
// Arcane-End

namespace Content.Trauma.Shared.Knowledge.Systems;

public abstract partial class SharedKnowledgeSystem
{
    [Dependency] private SharedEntityConditionsSystem _conditions = default!;
    [Dependency] private BorgBrainRelaySystem _borgBrainRelay = default!; // Arcane

    // Arcane-Start: Source ownership is tracked only for martial arts, on the authoritative server.
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _martialArtGrantTargets = new();
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _martialArtGrantBrains = new();
    // Arcane-End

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
            ApplyKnowledgeModifiers(brain, ent);
        RefreshBorgLanguages(ent.Owner);
    }
    // Arcane-Edit-End

    [SubscribeLocalEvent]
    private void OnBrainRemovedFromBorg(Entity<KnowledgeGrantOnWearComponent> ent, ref BrainRemovedFromBorgEvent args)
    // Arcane-Edit-Start
    {
        if (_borgBrainRelay.ResolveBrain(args.Brain) is { } brain)
        {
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

    [SubscribeLocalEvent]
    private void OnGrantKnowledgeChip(Entity<KnowledgeGrantOnWearComponent> ent, ref OrganChipInsertedEvent args)
    {
        if (args.Body is { } body)
            ApplyKnowledgeModifiers(body, ent);
    }

    [SubscribeLocalEvent]
    private void OnRemoveKnowledgeChip(Entity<KnowledgeGrantOnWearComponent> ent, ref OrganChipRemovedEvent args)
    {
        if (args.Body is { } body)
            RemoveKnowledgeModifiers(body, ent);
    }

    private void OnModifyGrantMapInit(Entity<ModifyKnowledgeGrantComponent> ent, ref MapInitEvent args)
    {
        AddGrantedSkills(ent.Owner, user: ent.Owner, ent.Comp.Skills);
        RemComp(ent, ent.Comp);
    }

    private void ApplyKnowledgeModifiers(EntityUid wearer, Entity<KnowledgeGrantOnWearComponent> ent)
    {
        ent.Comp.Applied = _conditions.TryConditions(wearer, ent.Comp.Conditions);
        DirtyField(ent, ent.Comp, nameof(KnowledgeGrantOnWearComponent.Applied));
        SetMartialArtGrantTarget(ent, wearer); // Arcane
        if (!ent.Comp.Applied || GetContainer(wearer) is not { } brain)
            return;

        // Handle Skills (Temporary Levels)
        foreach (var (id, level) in ent.Comp.Skills)
        {
            // Arcane-Start
            if (IsMartialArtPrototype(id))
                continue;
            // Arcane-End
            if (EnsureKnowledge(brain, id) is { } unit)
            {
                var wasDormant = IsDormantMartialArt(unit); // Arcane
                unit.Comp.EquipmentLevel += level; // Arcane-Edit: unit.Comp.TemporaryLevel += level; > unit.Comp.EquipmentLevel += level;
                Dirty(unit);
                RefreshRetainedMartialArt(brain, unit, wasDormant); // Arcane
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

        RefreshBorgLanguages(brain.Comp.Holder ?? wearer); // Arcane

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
    }

    // Arcane-Start
    /// <summary>
    /// Restore the equipment part of knowledge from implants that never left this body.
    /// Their applied state and the character's learned levels are not changed.
    /// </summary>
    private void RestoreRetainedImplantKnowledge(EntityUid wearer, bool transferMartialArts)
    {
        if (GetContainer(wearer) is not { } brain)
            return;

        RestoreRetainedImplantKnowledge(wearer, brain, transferMartialArts);
        if (brain.Owner != wearer)
            RestoreRetainedImplantKnowledge(brain.Owner, brain, transferMartialArts);

        RefreshBorgLanguages(brain.Comp.Holder ?? wearer);
    }

    private void RestoreRetainedImplantKnowledge(EntityUid target, Entity<KnowledgeContainerComponent> brain,
        bool transferMartialArts)
    {
        if (!TryComp<ImplantedComponent>(target, out var implants))
            return;

        foreach (var implant in implants.ImplantContainer.ContainedEntities)
        {
            if (!TryComp<KnowledgeGrantOnWearComponent>(implant, out var grant) || !grant.Applied)
                continue;

            if (transferMartialArts)
                SetMartialArtGrantTarget((implant, grant), target);

            foreach (var (id, level) in grant.Skills)
            {
                // Art grants are source-owned; body-bound martial arts were not reset on this transfer.
                if (IsMartialArtPrototype(id))
                    continue;

                if (EnsureKnowledge(brain, id, popup: false) is not { } unit)
                    continue;

                var wasDormant = IsDormantMartialArt(unit);
                unit.Comp.EquipmentLevel += level;
                Dirty(unit);
                RefreshRetainedMartialArt(brain, unit, wasDormant);
            }
        }
    }
    // Arcane-End

    private void RemoveKnowledgeModifiers(EntityUid wearer, Entity<KnowledgeGrantOnWearComponent> ent)
    {
        RemoveMartialArtGrantTarget(ent, wearer); // Arcane: revoke from the actual old brain.
        if (TerminatingOrDeleted(wearer) || !ent.Comp.Applied || GetContainer(wearer) is not { } brain)
            return;

        ent.Comp.Applied = false;
        DirtyField(ent, ent.Comp, nameof(KnowledgeGrantOnWearComponent.Applied));

        // Remove Skills
        foreach (var (id, level) in ent.Comp.Skills)
        {
            // Arcane-Start
            if (IsMartialArtPrototype(id))
                continue;
            // Arcane-End
            if (GetKnowledge(brain, id) is not { } unit)
                continue;

            unit.Comp.EquipmentLevel -= level; // Arcane-Edit: unit.Comp.TemporaryLevel = Math.Max(0, unit.Comp.TemporaryLevel - level); > unit.Comp.EquipmentLevel -= level;
            RefreshRetainedMartialArt(brain, unit); // Arcane

            // If they have no real levels and no more temp levels, clean up
            // Arcane-Edit-Start
            if (unit.Comp.Costs == null && unit.Comp.LearnedLevel == 0 &&
                unit.Comp.Experience == 0 && unit.Comp.EquipmentLevel == 0 &&
                unit.Comp.TemporaryLevel == 0 && unit.Comp.RoleBonus == 0 && unit.Comp.AntagBonus == 0)
            // Arcane-Edit-End
                RemoveKnowledge(brain, id);
            else
                Dirty(unit);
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

        RefreshBorgLanguages(brain.Comp.Holder ?? wearer); // Arcane

        // Remove Blocks
        foreach (var id in ent.Comp.Blocked.Keys)
        {
            if (GetKnowledge(brain, id) is { } unit && TryComp<MartialArtsKnowledgeComponent>(unit, out var martial))
            {
                martial.Blocked = --martial.TemporaryBlockedCounter == 0;
                Dirty(unit, martial);
            }
        }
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
        // Arcane-Start
        if (ent.Comp.Applied && ent.Comp.AppliedTarget is { } target)
            SetMartialArtGrantTarget((ent.Owner, ent.Comp), target);
        // Arcane-End
        if (!ent.Comp.Applied || GetContainer(user) is not { } brain)
            return;

        foreach (var (id, level) in skills)
        {
            // Arcane-Start
            if (IsMartialArtPrototype(id))
                continue;
            // Arcane-End
            if (EnsureKnowledge(brain, id) is { } unit)
            {
                var wasDormant = IsDormantMartialArt(unit); // Arcane
                unit.Comp.EquipmentLevel += level; // Arcane-Edit: unit.Comp.TemporaryLevel += level; > unit.Comp.EquipmentLevel += level;
                Dirty(unit);
                RefreshRetainedMartialArt(brain, unit, wasDormant); // Arcane
            }
        }
        RefreshBorgLanguages(brain.Comp.Holder ?? user); // Arcane
    }

    // Arcane-Start
    private static void AddMartialArtGrantIndex(Dictionary<EntityUid, HashSet<EntityUid>> index,
        EntityUid recipient, EntityUid source)
    {
        if (!index.TryGetValue(recipient, out var sources))
            index[recipient] = sources = new();
        sources.Add(source);
    }

    private static void RemoveMartialArtGrantIndex(Dictionary<EntityUid, HashSet<EntityUid>> index,
        EntityUid recipient, EntityUid source)
    {
        if (index.TryGetValue(recipient, out var sources) && sources.Remove(source) && sources.Count == 0)
            index.Remove(recipient);
    }

    private void SetMartialArtGrantTarget(Entity<KnowledgeGrantOnWearComponent> source, EntityUid recipient)
    {
        if (!_net.IsServer || _timing.ApplyingState)
            return;

        if (source.Comp.AppliedTarget is { } previous && previous != recipient)
            RemoveMartialArtGrantTarget(source, previous);

        source.Comp.AppliedTarget = recipient;
        if (!source.Comp.Applied || TerminatingOrDeleted(recipient))
        {
            RemoveMartialArtGrantTarget(source, recipient);
            return;
        }

        // Retain the physical recipient on the source even if it has no brain yet or no art grant yet.
        foreach (var id in source.Comp.Skills.Keys)
        {
            if (!IsMartialArtPrototype(id))
                continue;

            AddMartialArtGrantIndex(_martialArtGrantTargets, recipient, source.Owner);
            BindMartialArtGrant(source, GetContainer(recipient));
            return;
        }

        RemoveMartialArtGrantIndex(_martialArtGrantTargets, recipient, source.Owner);
        UnbindMartialArtGrant(source);
    }

    private void RemoveMartialArtGrantTarget(Entity<KnowledgeGrantOnWearComponent> source, EntityUid recipient)
    {
        if (!_net.IsServer || _timing.ApplyingState || source.Comp.AppliedTarget != recipient)
            return;

        source.Comp.AppliedTarget = null;
        RemoveMartialArtGrantIndex(_martialArtGrantTargets, recipient, source.Owner);
        UnbindMartialArtGrant(source);
    }

    [SubscribeLocalEvent]
    private void OnArtGrantShutdown(Entity<KnowledgeGrantOnWearComponent> source, ref ComponentShutdown args)
    {
        if (source.Comp.AppliedTarget is { } recipient)
            RemoveMartialArtGrantTarget(source, recipient);
    }

    [SubscribeLocalEvent]
    private void OnArtGrantHolderTerminating(Entity<KnowledgeHolderComponent> ent, ref EntityTerminatingEvent args)
        => ForgetMartialArtGrantTarget(ent.Owner);

    [SubscribeLocalEvent]
    private void OnArtGrantContainerTerminating(Entity<KnowledgeContainerComponent> ent, ref EntityTerminatingEvent args)
        => ForgetMartialArtGrantTarget(ent.Owner);

    private void ForgetMartialArtGrantTarget(EntityUid recipient)
    {
        if (!_net.IsServer || !_martialArtGrantTargets.Remove(recipient, out var sources))
            return;

        foreach (var source in sources)
        {
            if (TryComp<KnowledgeGrantOnWearComponent>(source, out var grant))
                RemoveMartialArtGrantTarget((source, grant), recipient);
        }
    }

    private void RebindMartialArtTarget(EntityUid recipient, Entity<KnowledgeContainerComponent>? brain)
    {
        if (!_net.IsServer || _timing.ApplyingState || !_martialArtGrantTargets.TryGetValue(recipient, out var sources))
            return;

        foreach (var source in new List<EntityUid>(sources))
        {
            if (TryComp<KnowledgeGrantOnWearComponent>(source, out var grant) && grant.Applied &&
                grant.AppliedTarget == recipient && !TerminatingOrDeleted(source))
                BindMartialArtGrant((source, grant), brain);
        }
    }

    private void BindMartialArtGrant(Entity<KnowledgeGrantOnWearComponent> source, Entity<KnowledgeContainerComponent>? brain)
    {
        if (source.Comp.AppliedMartialArtBrain != brain?.Owner)
            UnbindMartialArtGrant(source);

        if (brain is not { } current || TerminatingOrDeleted(current) || current.Comp.Container == null)
            return;

        source.Comp.AppliedMartialArtBrain = current.Owner;
        AddMartialArtGrantIndex(_martialArtGrantBrains, current.Owner, source.Owner);
        foreach (var (id, level) in source.Comp.Skills)
        {
            if (!IsMartialArtPrototype(id))
                continue;

            var unit = GetKnowledge(current, id);
            if (unit == null && level != 0)
                unit = EnsureKnowledge(current, id);

            if (unit is { } skill && _artQuery.TryComp(skill, out var art))
                SetMartialArtEquipmentSource(current, id, skill, art, source.Owner, level);
        }
    }

    private void UnbindMartialArtGrant(Entity<KnowledgeGrantOnWearComponent> source, bool cleanup = true)
    {
        if (source.Comp.AppliedMartialArtBrain is not { } previous)
            return;

        source.Comp.AppliedMartialArtBrain = null;
        RemoveMartialArtGrantIndex(_martialArtGrantBrains, previous, source.Owner);
        if (TerminatingOrDeleted(previous) || !_containerQuery.TryComp(previous, out var brain))
            return;

        // A source might have changed its granted levels. Revoke the recorded contribution, not its current prototype.
        Entity<KnowledgeContainerComponent> current = (previous, brain);
        foreach (var id in new List<EntProtoId>(brain.KnowledgeDict.Keys))
        {
            if (GetKnowledge(current, id) is { } unit && _artQuery.TryComp(unit, out var art) &&
                art.EquipmentSources.ContainsKey(source.Owner))
                SetMartialArtEquipmentSource(current, id, unit, art, source.Owner, 0, cleanup);
        }
    }

    private void SetMartialArtEquipmentSource(Entity<KnowledgeContainerComponent> brain, EntProtoId id,
        Entity<KnowledgeComponent> unit, MartialArtsKnowledgeComponent art, EntityUid source, int level, bool cleanup = true)
    {
        var previous = art.EquipmentSources.GetValueOrDefault(source);
        if (previous == level)
            return;

        var wasDormant = IsDormantMartialArt(unit);
        if (level == 0)
            art.EquipmentSources.Remove(source);
        else
            art.EquipmentSources[source] = level;

        unit.Comp.EquipmentLevel += level - previous;
        art.EquipmentAccess = false;
        foreach (var amount in art.EquipmentSources.Values)
        {
            if (amount > 0)
            {
                art.EquipmentAccess = true;
                break;
            }
        }

        Dirty(unit);
        Dirty(unit.Owner, art);
        RefreshRetainedMartialArt(brain, unit, wasDormant);

        if (cleanup && level == 0 && !art.PermanentAccess && !HasMartialArtPhysicalSources(unit) && unit.Comp.Costs == null &&
            unit.Comp.LearnedLevel == 0 && unit.Comp.Experience == 0 && unit.Comp.EquipmentLevel == 0 &&
            unit.Comp.TemporaryLevel == 0 && unit.Comp.RoleBonus == 0 && unit.Comp.AntagBonus == 0)
            RemoveKnowledge(brain, id);
    }

    private void DetachMartialArtBrainSources(EntityUid brain, HashSet<EntityUid> rebind)
    {
        if (!_net.IsServer || !_martialArtGrantBrains.TryGetValue(brain, out var sources))
            return;

        foreach (var source in new List<EntityUid>(sources))
        {
            if (!TryComp<KnowledgeGrantOnWearComponent>(source, out var grant))
                continue;

            rebind.Add(source);
            // The knowledge units are about to move or are about to be replaced.
            UnbindMartialArtGrant((source, grant), cleanup: false);
        }
    }

    private void RebindMartialArtSources(HashSet<EntityUid> sources)
    {
        if (!_net.IsServer)
            return;

        foreach (var source in sources)
        {
            if (TryComp<KnowledgeGrantOnWearComponent>(source, out var grant) && grant.AppliedTarget is { } recipient)
                SetMartialArtGrantTarget((source, grant), recipient);
        }
    }

    private void ForgetMartialArtGrantBrain(EntityUid brain)
    {
        if (!_net.IsServer || !_martialArtGrantBrains.Remove(brain, out var sources))
            return;

        foreach (var source in sources)
        {
            if (TryComp<KnowledgeGrantOnWearComponent>(source, out var grant) && grant.AppliedMartialArtBrain == brain)
                grant.AppliedMartialArtBrain = null;
        }
    }
    // Arcane-End
}
