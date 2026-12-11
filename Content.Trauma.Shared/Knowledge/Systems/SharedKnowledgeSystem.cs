// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Cloning;
using Content.Trauma.Shared.Language.Systems;
using Content.Shared.Body;
using Content.Shared.Mind.Components;
using Content.Shared.Polymorph;
/* // Arcane-Edit-Start
using Content.Shared.Random.Helpers;
*/ // Arcane-Edit-End
using Content.Shared.Whitelist;
using Content.Trauma.Common.CCVar;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Knowledge.Prototypes;
using Content.Trauma.Common.Knowledge.Systems;
using Content.Trauma.Common.Silicons.Borgs;
using Content.Trauma.Shared.MartialArts.Components;
using Content.Trauma.Shared.Mobs;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Content.Trauma.Shared.Language.Components; // Arcane

namespace Content.Trauma.Shared.Knowledge.Systems;

/// <summary>
/// This handles all knowledge related entities.
/// </summary>
public abstract partial class SharedKnowledgeSystem : CommonKnowledgeSystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] protected IConfigurationManager _cfg = default!;
    [Dependency] protected IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] protected ISharedPlayerManager _player = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedLanguageSystem _language = default!;
    [Dependency] private EntityQuery<AwakeMobComponent> _awakeQuery = default!;
    [Dependency] private EntityQuery<KnowledgeComponent> _query = default!;
    [Dependency] private EntityQuery<KnowledgeContainerComponent> _containerQuery = default!;
    [Dependency] private EntityQuery<KnowledgeHolderComponent> _holderQuery = default!;

    /// <summary>
    /// Every knowledge prototype and its data.
    /// </summary>
    public Dictionary<EntProtoId, KnowledgeComponent> AllKnowledges = new();
    /* // Arcane-Edit-Start
    public static readonly string[] MasteryNames = [
        "Unskilled",
        "Average",
        "Advanced",
        "Expert",
        "Master"
    ];
    */ // Arcane-Edit-End
    /// <summary>
    /// When knowledge is disabled only these skills can be added.
    /// </summary>
    public static readonly EntityWhitelist DisabledSkillWhitelist = new()
    {
        Components =
        [
            "LanguageKnowledge",
            "MartialArtsKnowledge"
        ]
    };

    private const int PracticeExperienceMultiplier = 2; // Arcane

    public bool SkillsEnabled;
    public override bool ActiveSkills => SkillsEnabled; // Arcane
    private bool _skillGain;
    /* // Arcane-Edit-Start
    private TimeSpan _nextUpdate;
    private TimeSpan _updateDelay = TimeSpan.FromSeconds(1);
    private float _learnChance = 0.2f;
    */ // Arcane-Edit-End

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        InitializeMartialArts();
        InitializeLanguage();
        InitializeOnWear();
        InitializeSkillBonuses(); // Arcane

        Subs.CVar(_cfg, TraumaCVars.SkillsEnabled, x => SkillsEnabled = x, true);
        Subs.CVar(_cfg, TraumaCVars.SkillGain, x => _skillGain = x, true);

        LoadSkillPrototypes();
    }

    // Arcane-Edit-Start: Apply accumulated practice immediately rather than polling for a random roll.
    private void ApplyExperience(Entity<KnowledgeComponent> skill, EntityUid target, long gained, int cap)
    {
        var old = skill.Comp.LearnedLevel;
        var (level, experience) = SkillProgression.Advance(old, skill.Comp.Experience, gained, cap);
        skill.Comp.LearnedLevel = level;
        skill.Comp.Experience = experience;
        Dirty(skill);

        if (level != old)
            SkillPopup(Loc.GetString("knowledge-level-up-popup", ("knowledge", Name(skill)), ("mastery", level)), target);
    }
    // Arcane-Edit-End

    [SubscribeLocalEvent]
    private void OnContainerStartup(Entity<KnowledgeContainerComponent> ent, ref ComponentStartup args)
    {
        EnsureContainer(ent);
        if (ent.Comp.BodyOwned) // Arcane
            LinkContainer(ent.Owner, ent); // Arcane
    }

    [SubscribeLocalEvent]
    private void OnContainerShutdown(Entity<KnowledgeContainerComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Container is { } container)
            _container.ShutdownContainer(container);
    }

    protected void LinkContainer(EntityUid target, Entity<KnowledgeContainerComponent> ent)
    {
        // its all networked
        if (_timing.ApplyingState)
            return;

        var holder = EnsureComp<KnowledgeHolderComponent>(target);
        if (holder.KnowledgeEntity == ent.Owner)
            return; // no change

        DebugTools.Assert(ent.Comp.Holder == null,
            $"Tried to link {ToPrettyString(target)} to {ToPrettyString(ent)} but it was already linked to another holder {ToPrettyString(ent.Comp.Holder)}!");
        DebugTools.Assert(holder.KnowledgeEntity == null,
            $"Tried to link {ToPrettyString(target)} to {ToPrettyString(ent)} but it was already linked to another container {ToPrettyString(holder.KnowledgeEntity)}!");

        holder.KnowledgeEntity = ent;
        Dirty(target, holder);
        ent.Comp.Holder = target;
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.Holder));
    }

    private void UnlinkContainer(EntityUid target, Entity<KnowledgeContainerComponent> ent)
    {
        // its all networked
        if (_timing.ApplyingState ||
            !_holderQuery.TryComp(target, out var holder) ||
            holder.KnowledgeEntity == null) // already unlinked
            return;

        DebugTools.Assert(ent.Comp.Holder == target,
            $"Tried to unlink {ToPrettyString(target)} from {ToPrettyString(ent)} but it was linked to a different holder {ToPrettyString(ent.Comp.Holder)}!");
        DebugTools.Assert(holder.KnowledgeEntity == ent.Owner,
            $"Tried to unlink {ToPrettyString(target)} from {ToPrettyString(ent)} but it was linked to a different container {ToPrettyString(holder.KnowledgeEntity)}!");

        holder.KnowledgeEntity = null;
        Dirty(target, holder);
        ent.Comp.Holder = null;
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.Holder));
    }

    [SubscribeLocalEvent]
    private void OnOrganInserted(Entity<KnowledgeContainerComponent> ent, ref OrganGotInsertedEvent args)
    {
        // Arcane-Start: Native body-owned knowledge takes priority over an implanted container.
        if (TryComp<KnowledgeContainerComponent>(args.Target, out var own) && own.BodyOwned)
            return;
        // Arcane-End
        LinkContainer(args.Target, ent);
        RecomputeChipModifiers(args.Target); // Arcane
    }

    [SubscribeLocalEvent]
    private void OnOrganRemoved(Entity<KnowledgeContainerComponent> ent, ref OrganGotRemovedEvent args)
    {
        if (TryComp<KnowledgeContainerComponent>(args.Target, out var own) && own.BodyOwned) // Arcane
            return; // Arcane

        // Arcane-Start: A removed brain keeps learned knowledge, not the previous body's chips.
        SyncSkillBonuses(ent, new Dictionary<EntProtoId, int>());
        // Arcane-End
        UnlinkContainer(args.Target, ent);
        RecomputeChipModifiers(args.Target); // Arcane
    }

    [SubscribeLocalEvent]
    private void OnBorgBrainInserted(Entity<KnowledgeContainerComponent> ent, ref BorgBrainInsertedEvent args)
    {
        LinkContainer(args.Chassis, ent);
    }

    [SubscribeLocalEvent]
    private void OnBorgBrainRemoved(Entity<KnowledgeContainerComponent> ent, ref BorgBrainRemovedEvent args)
    {
        UnlinkContainer(args.Chassis, ent);
    }

    [SubscribeLocalEvent]
    private void OnCloneTransfer(Entity<KnowledgeHolderComponent> ent, ref TransferredToCloneEvent args) // Arcane-Edit: brain > original body is the event target
    {
        TransferKnowledge(ent, args.Cloned);
    }

    [SubscribeLocalEvent]
    private void OnPolymorphed(Entity<KnowledgeHolderComponent> ent, ref PolymorphedEvent args)
    {
        if (ent.Owner == args.OldEntity)
            TransferKnowledge(ent, args.NewEntity);
    }

    [SubscribeLocalEvent]
    private void OnMindAdded(Entity<KnowledgeHolderComponent> ent, ref MindAddedMessage args)
    {
        // all player-controlled mobs can use knowledge
        // carps learning how to cook..?
        EnsureKnowledgeContainer(ent);
    }

    [SubscribeLocalEvent]
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            LoadSkillPrototypes();
    }

    private void LoadSkillPrototypes()
    {
        AllKnowledges.Clear();
        var name = Factory.GetComponentName<KnowledgeComponent>();
        foreach (var proto in ProtoMan.EnumeratePrototypes<EntityPrototype>())
        {
            // TODO: replace with TryComp after engine update
            if (!proto.TryGetComponent<KnowledgeComponent>(name, out var comp))
                continue;

            AllKnowledges[proto.ID] = comp;
        }
    }

    /// <summary>
    /// Attempts to transfer all knowledge from one entity (container or holder) to another (holder).
    /// </summary>
    public void TransferKnowledge(EntityUid ent, EntityUid otherHolder)
    {
        // Arcane-Edit-Start: Transfer the learned state and independent role slots, not the body's chip effects.
        if (!_net.IsServer || GetContainer(ent) is not { } from)
            return;

        var to = EnsureKnowledgeContainer(otherHolder);
        if (from.Owner == to.Owner)
            return;

        var learned = CaptureLearning(from);
        to.Comp.RoleBonuses = new(from.Comp.RoleBonuses);
        to.Comp.AntagBonuses = new(from.Comp.AntagBonuses);
        to.Comp.ChipDebuffResistances = new(from.Comp.ChipDebuffResistances);
        DirtySkillBonusSlots(to);
        ApplyLearning(to, learned);
        RecomputeChipModifiers(otherHolder);

        from.Comp.RoleBonuses.Clear();
        from.Comp.AntagBonuses.Clear();
        from.Comp.ChipDebuffResistances.Clear();
        DirtySkillBonusSlots(from);
        ApplyLearning(from, new Dictionary<EntProtoId, LearnedSkill>());
        RecomputeChipModifiers(from.Comp.Holder ?? from.Owner);
        // Arcane-Edit-End
    }

    /// <summary>
    /// Shows a skill popup to a user, respecting the popup cooldown.
    /// Can be called from server, client or both.
    /// Can be hidden by client skill popups setting.
    /// </summary>
    public void SkillPopup(string popup, EntityUid user)
    {
        var ev = new SkillPopupEvent(popup);
        if (_net.IsServer)
            RaiseNetworkEvent(ev, user);
        else if (_player.LocalEntity == user && _timing.IsFirstTimePredicted)
            RaiseLocalEvent(ev);
    }

    // Arcane-Edit-Start: Deterministic discovery, level thresholds and exact per-source caps.
    public void AddExperience(Entity<KnowledgeContainerComponent> ent, [ForbidLiteral] EntProtoId id, int xp,
        int levelCap = SkillProgression.MaxSkillLevel, bool popup = true)
    {
        if (!_skillGain || _timing.ApplyingState || xp <= 0 || ent.Comp.Holder is not { } holder)
            return;

        var unit = GetKnowledge(ent, id);
        if (unit == null)
        {
            if (!AllKnowledges.TryGetValue(id, out var prototype) || prototype.Complex)
                return;

            unit = EnsureKnowledge(ent, id, popup: popup);
        }

        if (unit is { } skill)
            AddExperience(skill.AsNullable(), holder, xp, levelCap);
    }

    public void AddExperience(Entity<KnowledgeComponent?> ent, EntityUid target, int added,
        int limit = SkillProgression.MaxSkillLevel, bool practice = true)
    {
        if (!_skillGain || _timing.ApplyingState || added <= 0 || !_query.Resolve(ent, ref ent.Comp))
            return;

        var cap = limit < 0 ? ent.Comp.MaxLevel : Math.Min(limit, ent.Comp.MaxLevel);
        var now = _timing.CurTime;
        if (now < ent.Comp.TimeToNextExperience || ent.Comp.LearnedLevel >= cap)
            return;

        ent.Comp.BonusOnly = false;
        ent.Comp.TimeToNextExperience = now + ent.Comp.TimeBetweenExperience;
        ApplyExperience((ent, ent.Comp), target,
            (long) added * (practice ? PracticeExperienceMultiplier : 1) + ent.Comp.BonusExperience, cap);

        var update = new UpdateExperienceEvent();
        RaiseLocalEvent(target, ref update);
    }
    // Arcane-Edit-End

    public (ProtoId<KnowledgeCategoryPrototype> Category, KnowledgeInfo Info) GetKnowledgeInfo(Entity<KnowledgeComponent> ent)
    {
        var meta = MetaData(ent);
        var name = meta.EntityName;
        var desc = meta.EntityDescription;
        // Arcane-Edit-Start: the UI formats a level once per changed row
        var knowledgeInfo = new KnowledgeInfo(name, desc, ent.Comp.Color, ent.Comp.Sprite, ent.Comp.LearnedLevel, ent.Comp.NetLevel, ent.Comp.Experience, ent.Comp.ExperienceCost, meta.EntityPrototype?.ID ?? name)
        {
            RoleLevel = ent.Comp.RoleLevel,
            AntagLevel = ent.Comp.AntagLevel,
            ChipLevel = ent.Comp.TemporaryLevel,
            EquipmentLevel = ent.Comp.EquipmentLevel,
            MaxLevel = ent.Comp.MaxLevel,
        };
        // Arcane-Edit-End
        // TODO: make this an event raised on ent
        // Arcane-Edit-Start: Present the same proficiency that controls comprehension and speech.
        if (_langQuery.HasComp(ent))
        {
            var locKey = ent.Comp.NetLevel switch
            {
                >= LanguageKnowledgeComponent.SpeakLevel => "knowledge-language-speaks-understands",
                LanguageKnowledgeComponent.UnderstandLevel => "knowledge-language-understands",
                _ => "knowledge-language-unfamiliar",
            };
        // Arcane-Edit-End

            knowledgeInfo.Name = Loc.GetString(locKey, ("language", name));
        }
        else if (TryComp<MartialArtsKnowledgeComponent>(ent, out var martialKnowledge))
        {
            knowledgeInfo.Name = Loc.GetString("knowledge-martial-arts-name", ("name", name));
        }
        else
        {
            knowledgeInfo.Name = name;
        }
        return (ent.Comp.Category, knowledgeInfo);
    }

    /// <summary>
    /// Increase a knowledge unit's level for a target entity.
    /// This sets the level to max(current, new), NOT adding.
    /// If it does not exist it will be created.
    /// </summary>
    /// <returns>
    /// Null if spawning it fails.
    /// </returns>
    public Entity<KnowledgeComponent>? EnsureKnowledge(Entity<KnowledgeContainerComponent> ent, [ForbidLiteral] EntProtoId id, int level = 0, bool popup = true, bool bonusOnly = false) // Arcane-Edit: persisted only > permit temporary bonus units
    {
        if (!SkillsEnabled && _whitelist.IsWhitelistFail(DisabledSkillWhitelist, id))
            return null; // no crafting etc skills when disabled

        if (GetKnowledge(ent, id) is { } existing)
        {
            // Arcane-Start
            if (!bonusOnly)
                existing.Comp.BonusOnly = false;
            level = Math.Clamp(level, 0, existing.Comp.MaxLevel);
            // Arcane-End
            if (existing.Comp.LearnedLevel < level)
            {
                existing.Comp.LearnedLevel = level;
                Dirty(existing, existing.Comp);
            }
            return existing;
        }

        PredictedTrySpawnInContainer(id, ent.Owner, KnowledgeContainerComponent.ContainerId, out var spawned);
        if (spawned is not { } unit)
        {
            Log.Error($"Failed to spawn knowledge {id} for {ToPrettyString(ent)}!");
            return null;
        }

        var comp = _query.Comp(unit);
        comp.BonusOnly = bonusOnly; // Arcane
        comp.LearnedLevel = Math.Clamp(level, 0, comp.MaxLevel); // Arcane-Edit: unbounded > knowledge-type cap
        Dirty(unit, comp);

        ent.Comp.KnowledgeDict[id] = unit;
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.KnowledgeDict));

        if (ent.Comp.Holder is not { } holder)
            return (unit, comp); // added knowledge to a loose brain...

        var ev = new KnowledgeAddedEvent(ent, holder);
        RaiseLocalEvent(unit, ref ev);

        if (popup)
        {
            var msg = Loc.GetString("knowledge-unit-learned-popup", ("knowledge", Name(unit)));
            SkillPopup(msg, holder);
        }
        return (unit, comp);
    }

    /// <summary>
    /// Raises a skill's mastery level by some number.
    /// Adds the skill if it's missing.
    /// </summary>
    public Entity<KnowledgeComponent>? RaiseMastery(Entity<KnowledgeContainerComponent> ent, [ForbidLiteral] EntProtoId id, int mastery, bool popup = true)
    {
        if (EnsureKnowledge(ent, id, popup: popup) is not { } unit)
            return null;

        mastery += GetMastery(unit.Comp.LearnedLevel);
        var level = GetInverseMastery(mastery);
        unit.Comp.LearnedLevel = Math.Min(level, unit.Comp.MaxLevel); // Arcane-Edit: 100 > knowledge-type cap
        Dirty(unit);
        return unit;
    }

    /// <summary>
    /// Adds a list of knowledge units to a knowledge container.
    /// </summary>
    public void AddKnowledgeUnits(EntityUid target, Dictionary<EntProtoId, int> knowledgeList, bool popup = false)
    {
        if (GetContainer(target) is not { } ent)
            return;

        foreach (var (id, level) in knowledgeList)
        {
            EnsureKnowledge(ent, id, level, popup);
        }

        var updateEv = new UpdateExperienceEvent();
        RaiseLocalEvent(target, ref updateEv);
    }

    /// <summary>
    /// Removes a knowledge unit from a container. Will not remove a knowledge unit if it's marked as unremoveable,
    /// unless force parameter is true.
    /// </summary>
    public EntityUid? RemoveKnowledge(EntityUid target, [ForbidLiteral] EntProtoId id, bool force = false)
    {
        if (_timing.ApplyingState || // containers and KnowledgeDict are networked, state handling doesnt need to do anything
            GetContainer(target) is not { } ent ||
            ent.Comp.Container is not { } container ||
            GetKnowledge(ent, id) is not { } unit ||
            unit.Comp.Unremoveable && !force ||
            !_container.Remove(unit.Owner, container, reparent: false, force: force))
            return null;

        ent.Comp.KnowledgeDict.Remove(id);
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.KnowledgeDict));

        // Arcane-Edit-Start: A loose borg brain can lose temporary chassis knowledge.
        if (ent.Comp.ActiveLanguage == unit.Owner)
            ChangeLanguage(ent, null);

        if (ent.Comp.Holder is { } holder)
        {
            var ev = new KnowledgeRemovedEvent(ent, holder);
            RaiseLocalEvent(unit, ref ev);
            SkillPopup(Loc.GetString("knowledge-unit-forgotten-popup", ("knowledge", Name(unit))), holder);
        }
        else if (ent.Comp.ActiveMartialArt == unit.Owner)
        {
            ent.Comp.ActiveMartialArt = null;
            DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.ActiveMartialArt));
        }
        // Arcane-Edit-End

        QueueDel(unit);

        return target;
    }

    /// <summary>
    /// Gets a knowledge unit based on its entity prototype ID.
    /// </summary>
    /// <returns>
    /// Null if the target is not a knowledge container, or if knowledge unit wasn't found.
    /// </returns>
    public override Entity<KnowledgeComponent>? GetKnowledge(EntityUid target, [ForbidLiteral] EntProtoId id)
        => GetContainer(target) is { } ent
            ? GetKnowledge(ent, id)
            : null;

    /// <summary>
    /// Get the net level of knowledge an entity has for an ID, defaulting to 0 if missing.
    /// </summary>
    public int GetKnowledgeLevel(EntityUid target, [ForbidLiteral] EntProtoId id)
        => GetContainer(target) is { } ent
            ? GetKnowledge(ent, id)?.Comp.NetLevel ?? 0
            : 0;

    public Entity<KnowledgeComponent>? GetKnowledge(Entity<KnowledgeContainerComponent> ent, [ForbidLiteral] EntProtoId id)
        => ent.Comp.KnowledgeDict.TryGetValue(id, out var unit) && _query.TryComp(unit, out var comp)
            ? (unit, comp)
            : null;

    /// <summary>
    /// Returns all knowledge units inside the container component.
    /// </summary>
    public List<Entity<KnowledgeComponent>>? TryGetAllKnowledgeUnits(EntityUid target)
    {
        if (GetContainer(target) is not { } ent)
            return null;

        var found = new List<Entity<KnowledgeComponent>>();
        foreach (var unit in ent.Comp.KnowledgeDict.Values)
        {
            if (_query.TryComp(unit, out var comp))
                found.Add((unit, comp));
        }

        return found;
    }

    /// <summary>
    /// Returns the first knowledge entity of the target that has a given component.
    /// </summary>
    public EntityUid? HasKnowledgeComp<T>(EntityUid target) where T : IComponent
    {
        if (GetContainer(target)?.Comp.Container is not { } container)
            return null;

        var query = GetEntityQuery<T>();
        foreach (var knowledge in container.ContainedEntities)
        {
            if (query.HasComp(knowledge))
                return target;
        }

        return null;
    }

    /// <summary>
    /// Returns all knowledge entities that have a required component.
    /// </summary>
    public List<Entity<T, KnowledgeComponent>>? GetKnowledgeWith<T>(EntityUid target) where T : IComponent
    {
        if (GetContainer(target)?.Comp.Container is not { } container)
            return null;

        var knowledgeEnts = new List<Entity<T, KnowledgeComponent>>();
        var query = GetEntityQuery<T>();
        foreach (var knowledge in container.ContainedEntities)
        {
            if (!_query.TryComp(knowledge, out var knowledgeComp))
                continue;

            if (query.TryComp(knowledge, out var comp))
                knowledgeEnts.Add((knowledge, comp, knowledgeComp));
        }

        return knowledgeEnts;
    }

    /// <summary>
    /// Returns true if an entity is a knowldge holder, regardless of having a container set.
    /// </summary>
    public bool IsHolder(EntityUid target)
        => _holderQuery.HasComp(target);

    public override void ClearKnowledge(EntityUid target, bool deleteAll)
    {
        if (GetContainer(target) is not { } ent)
            return;

        ent.Comp.KnowledgeDict.Clear();
        DirtyField(ent, ent.Comp, nameof(KnowledgeContainerComponent.KnowledgeDict));
        ChangeMartialArts(ent, target, null);
        ChangeLanguage(ent, null);
        if (deleteAll && ent.Comp.Container is { } container)
        {
            foreach (var entity in container.ContainedEntities)
            {
                QueueDel(entity);
            }
        }
    }

    /// <summary>
    /// Get the knowledge container (brain) of a potential knowledge holder (mob, borg, etc or a brain)
    /// </summary>
    public Entity<KnowledgeContainerComponent>? GetContainer(EntityUid uid)
    {
        // if called with a brain, return itself
        if (_containerQuery.TryComp(uid, out var comp))
            return (uid, comp);

        // otherwise try use the cached brain
        if (_holderQuery.CompOrNull(uid)?.KnowledgeEntity is not { } ent || TerminatingOrDeleted(ent))
            return null;

        if (_containerQuery.TryComp(ent, out var container))
            return (ent, container);

        Log.Error($"Knowledge entity {ToPrettyString(ent)} of holder {ToPrettyString(uid)} did not have KnowledgeContainerComponent!");
        return null;
    }

    /// <summary>
    /// Relays an event to all knowledge entities a mob has.
    /// Does nothing if the mob is asleep or crit/dead.
    /// </summary>
    public void RelayEvent<T>(Entity<KnowledgeHolderComponent> ent, ref T args) where T : notnull
    {
        if (!_awakeQuery.HasComp(ent) || GetContainer(ent)?.Comp.Container is not { } container)
            return;

        foreach (var unit in container.ContainedEntities)
        {
            RaiseLocalEvent(unit, ref args);
        }
    }

    /// <summary>
    /// Relays an event to all non-martial arts knowledges a mob has.
    /// It also relays it to the active martial art, but not any inactive oens.
    /// </summary>
    public void RelayActiveEvent<T>(Entity<KnowledgeHolderComponent> ent, ref T args) where T : notnull
    {
        if (!_awakeQuery.HasComp(ent) || GetContainer(ent) is not {} brain || brain.Comp.Container is not {} container)
            return;

        foreach (var unit in container.ContainedEntities)
        {
            // dont relay to inactive martial arts
            if (_artQuery.HasComp(unit) && unit != brain.Comp.ActiveMartialArt)
                continue;

            RaiseLocalEvent(unit, ref args);
        }
    }

    public void RelayMartialArt<T>(Entity<KnowledgeHolderComponent> ent, ref T args) where T : notnull
    {
        if (_awakeQuery.HasComp(ent) && GetActiveMartialArt(ent) is {} skill)
            RaiseLocalEvent(skill, ref args);
    }

    public override Dictionary<EntProtoId, int> GetSkillMasteries(EntityUid target)
    {
        var skills = new Dictionary<EntProtoId, int>();
        if (GetContainer(target) is not {} brain)
            return skills;

        foreach (var (id, unit) in brain.Comp.KnowledgeDict)
        {
            skills[id] = GetMastery(unit);
        }
        return skills;
    }

    public string GetMasteryString(Entity<KnowledgeComponent> ent)
        => GetMasteryString(GetMastery(ent.Comp.NetLevel));

    // Arcane-Edit-Start
    public override string GetMasteryString(int mastery)
        => GetMastery(mastery).ToString();

    public override int GetMastery(int level)
        => Math.Clamp(level, SkillProgression.MinSkillLevel, SkillProgression.MaxSkillLevel);
    // Arcane-Edit-End

    public override int GetMastery(EntityUid uid)
        => GetMastery(GetLevel(uid));

    /// <summary>
    /// Get the level of a knowledge entity, defaulting to 0 for bad entities.
    /// Applies temporary levels from e.g. equipment.
    /// </summary>
    public int GetLevel(EntityUid uid)
        => _query.TryComp(uid, out var comp)
            ? comp.NetLevel // Arcane-Edit: global clamp > knowledge-type clamp
            : 0;

    // Arcane-Edit-Start: Levels no longer have a separate mastery scale or dice table.
    public override int GetInverseMastery(int mastery) => GetMastery(mastery);

    public override float SharpCurve(Entity<KnowledgeComponent> knowledge, int offset = 0,
        float inverseScale = SkillProgression.MaxSkillLevel)
        => SharpCurve(knowledge.Comp.NetLevel, offset, inverseScale);

    public float SharpCurve(int level, int offset = 0, float inverseScale = SkillProgression.MaxSkillLevel)
    {
        var linear = (level + offset) / inverseScale;
        return linear * linear;
    }
    // Arcane-Edit-End

    private Container EnsureContainer(Entity<KnowledgeContainerComponent> ent)
    {
        if (ent.Comp.Container != null)
            return ent.Comp.Container;

        ent.Comp.Container = _container.EnsureContainer<Container>(ent.Owner, KnowledgeContainerComponent.ContainerId);
        return ent.Comp.Container;
    }

    public Entity<KnowledgeContainerComponent> EnsureKnowledgeContainer(EntityUid uid)
    {
        EnsureComp<KnowledgeHolderComponent>(uid);
        if (GetContainer(uid) is { } brain)
            return brain;

        // if there's no brain store knowledge on the mob itself
        var comp = EnsureComp<KnowledgeContainerComponent>(uid);
        LinkContainer(uid, (uid, comp));
        return (uid, comp);
    }
}

/// <summary>
/// Raised on a knowledge entity after it gets added to a container.
/// </summary>
[ByRefEvent]
public record struct KnowledgeAddedEvent(Entity<KnowledgeContainerComponent> Container, EntityUid Holder);

/// <summary>
/// Raised on a knowledge entity after it has been removed from a container, before deleting it.
/// </summary>
[ByRefEvent]
public record struct KnowledgeRemovedEvent(Entity<KnowledgeContainerComponent> Container, EntityUid Holder);

/// <summary>
/// Raised on an active knowledge entity just before deactivating it.
/// </summary>
[ByRefEvent]
public record struct KnowledgeEnabledEvent(Entity<KnowledgeContainerComponent> Container, EntityUid Holder);

/// <summary>
/// Raised on an active knowledge entity just after activating it.
/// </summary>
[ByRefEvent]
public record struct KnowledgeDisabledEvent(Entity<KnowledgeContainerComponent> Container, EntityUid Holder);

/// <summary>
/// Event to try show a skill popup to the user.
/// Both networked and raised locally if predicted.
/// </summary>
[Serializable, NetSerializable]
public sealed class SkillPopupEvent(string popup) : EntityEventArgs
{
    public readonly string Popup = popup;
}
