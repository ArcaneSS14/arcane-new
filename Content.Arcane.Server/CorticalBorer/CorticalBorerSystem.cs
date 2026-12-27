// SPDX-FileCopyrightText: 2025 Coenx-flex
// SPDX-FileCopyrightText: 2025 Cojoke
// SPDX-FileCopyrightText: 2025 ScyronX
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared.Body.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.DoAfter;
using Content.Server.EUI;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Medical;
using Content.Server.Medical.Components;
using Content.Server.Objectives;
using Content.Server.Polymorph.Components;
using Content.Server.Stunnable;
using Content.Arcane.Shared.CorticalBorer;
using Content.Arcane.Shared.CorticalBorer.Components;
using Content.Shared.Actions.Components;
using Content.Shared.Administration.Logs;
using Content.Shared.Alert;
using Content.Shared.Body.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Inventory;
using Content.Shared.MedicalScanner;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Trauma.Common.Polymorph;
using Content.Trauma.Shared.Containers;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Arcane.Server.CorticalBorer;

public sealed partial class CorticalBorerSystem : SharedCorticalBorerSystem
{
    private static readonly TimeSpan BorerUpdateInterval = TimeSpan.FromSeconds(0.25);
    private TimeSpan _nextBorerUpdate;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private HealthAnalyzerSystem _analyzer = default!;
    [Dependency] private DoAfterSystem _doAfter = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private UserInterfaceSystem _userInterfaceSystem = default!;
    [Dependency] private ISharedAdminLogManager _admin = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private GhostRoleSystem _ghost = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private ChatSystem _chatSystem = default!;
    [Dependency] private StunSystem _stun = default!;
    [Dependency] private EuiManager _euiManager = default!;
    [Dependency] private ActorSystem _actor = default!;
    [Dependency] private DamageableSystem _damageable = default!;

    private const string HeadSlot = "head";
    private const string HostMindContainer = "PlayerMindContainer";

    private const string EndControlAction = "ActionBorerEndControlHost";
    private static readonly EntProtoId ForceSpeakAction = "ActionBorerForceSpeakHost";
    private readonly Dictionary<EntityUid, CorticalBorerWillingHostEui> _willingHostRequests = new();

    public override void Initialize()
    {
        SubscribeAbilities();

        SubscribeLocalEvent<CorticalBorerComponent, ComponentStartup>(OnStartup);

        SubscribeLocalEvent<CorticalBorerComponent, CorticalBorerDispenserInjectMessage>(OnInjectReagentMessage);
        SubscribeLocalEvent<CorticalBorerComponent, CorticalBorerDispenserSetInjectAmountMessage>(
            OnSetInjectAmountMessage);

        SubscribeLocalEvent<InventoryComponent, InfestHostAttempt>(OnInfestHostAttempt);
        SubscribeLocalEvent<CorticalBorerComponent, CheckTargetedSpeechEvent>(OnSpeakEvent);

        SubscribeLocalEvent<CorticalBorerComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<CorticalBorerComponent, MindRemovedMessage>(OnMindRemoved);
        SubscribeLocalEvent<RoleAddedEvent>(OnRoleAdded);

        SubscribeLocalEvent<CorticalBorerComponent, BoundUserInterfaceMessageAttempt>(OnBorerUiAttempt);
        SubscribeLocalEvent<CorticalBorerComponent, BoundUIOpenedEvent>(OnBorerUiOpened);
        SubscribeLocalEvent<CorticalBorerComponent, BoundUIClosedEvent>(OnBorerUiClosed);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnWillingHostDetached);
        SubscribeLocalEvent<CorticalBorerComponent, CorticalBorerForceSpeakMessage>(OnForceSpeakMessage);

        SubscribeLocalEvent<CorticalBorerComponent, CorticalBorerSurgicallyRemovedEvent>(OnSurgicallyRemoved);
        SubscribeLocalEvent<CorticalBorerComponent, EntityTerminatingEvent>(OnBorerTerminating);
        SubscribeLocalEvent<CorticalBorerComponent, ComponentShutdown>(OnBorerShutdown);
        SubscribeLocalEvent<CorticalBorerComponent, EntGotRemovedFromContainerMessage>(OnBorerContainerRemoved);

        SubscribeLocalEvent<CorticalBorerInfestedComponent, BeforePolymorphedEvent>(OnBeforeHostPolymorphed,
            before: [typeof(ContentContainerSystem)]);
        SubscribeLocalEvent<CorticalBorerInfestedComponent, EntParentChangedMessage>(OnHostParentChanged);
        SubscribeLocalEvent<ObjectivesTextCollectEvent>(OnObjectivesTextCollect);
    }

    private void OnStartup(Entity<CorticalBorerComponent> ent, ref ComponentStartup args)
    {
        // Add actions
        foreach (var actionId in ent.Comp.InitialCorticalBorerActions)
        {
            Actions.AddAction(ent, actionId);
        }

        _alerts.ShowAlert(ent.Owner, ent.Comp.ChemicalAlert);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextBorerUpdate)
            return;

        _nextBorerUpdate = _timing.CurTime + BorerUpdateInterval;

        var borerQuery = EntityQueryEnumerator<CorticalBorerComponent>();
        while (borerQuery.MoveNext(out var borerUid, out var comp))
        {
            if (_timing.CurTime < comp.UpdateTimer)
                continue;

            comp.UpdateTimer = _timing.CurTime + TimeSpan.FromSeconds(comp.UpdateCooldown);

#pragma warning disable CS0618
             if (!comp.Host.HasValue)
            {
                _alerts.ClearAlert(borerUid, comp.SugarAlert);
                continue;
            }

            var chemicalGeneration = comp.ChemicalGenerationRate;

            if (IsWillingHost((borerUid, comp), comp.Host.Value))
                chemicalGeneration = (int) MathF.Ceiling(chemicalGeneration * comp.WillingHostChemicalGenerationMultiplier);

            UpdateChemicals((borerUid, comp), chemicalGeneration);
            _damageable.TryChangeDamage(borerUid, comp.HealingDamage);
            if (HasBorerProtection(comp.Host.Value))
                _alerts.ShowAlert(borerUid, comp.SugarAlert);
            else
                _alerts.ClearAlert(borerUid, comp.SugarAlert);
#pragma warning restore CS0618
        }

        var infestedQuery = EntityQueryEnumerator<CorticalBorerInfestedComponent>();
        while (infestedQuery.MoveNext(out var hostUid, out var comp))
        {
#pragma warning disable CS0618
            if (_timing.CurTime >= comp.ControlTimeEnd)
                EndControl((hostUid, comp));
#pragma warning restore CS0618
        }
    }

    private void OnSpeakEvent(EntityUid uid, CorticalBorerComponent comp, CheckTargetedSpeechEvent args)
    {
        args.ChatTypeIgnore.Add(InGameICChatType.CollectiveMind);
        args.Handled = true;

        if (comp.Host is not { } host || TerminatingOrDeleted(host) ||
            !TryComp<CorticalBorerInfestedComponent>(host, out var infested) ||
            infested.Borer.Owner != uid)
            return;

        args.Targets.Add(uid);
        args.Targets.Add(host);
    }

    public void UpdateChemicals(Entity<CorticalBorerComponent> ent, int change)
    {
        var (_, comp) = ent;
        var previous = comp.ChemicalPoints;
        var current = Math.Clamp(previous + change, 0, comp.ChemicalPointCap);
        if (previous == current)
            return;

        comp.ChemicalPoints = current;
        if (UI.IsUiOpen(ent.Owner, CorticalBorerDispenserUiKey.Key, ent.Owner) &&
            (change < 0 || current == comp.ChemicalPointCap ||
             comp.UiUpdateInterval > 0 && current / comp.UiUpdateInterval != previous / comp.UiUpdateInterval))
            UpdateUiState(ent);

        _alerts.ShowAlert(ent.Owner, comp.ChemicalAlert);
        Dirty(ent);
    }

    private void OnInfestHostAttempt(Entity<InventoryComponent> entity, ref InfestHostAttempt args)
    {
        if (!_inventory.TryGetSlotEntity(entity.Owner, HeadSlot, out var headUid) ||
            !TryComp(headUid, out IngestionBlockerComponent? blocker) ||
            !blocker.Enabled)
            return;

        args.Blocker = headUid;
        args.Cancel();
    }

    /// <summary>
    /// Attempts to inject the Borer's host with chems
    /// </summary>
    public bool TryInjectHost(Entity<CorticalBorerComponent> ent,
        CorticalBorerChemicalPrototype chemicalPrototype,
        float chemAmount)
    {
        var (uid, comp) = ent;
        var requiredChemPoints = (int) Math.Ceiling(chemAmount * chemicalPrototype.Cost);

        if (requiredChemPoints <= 0)
            return false;

        // Need a host to inject something
        if (!comp.Host.HasValue)
        {
            Popup.PopupEntity(Loc.GetString("cortical-borer-no-host"), uid, uid, PopupType.Medium);
            return false;
        }

        // Sugar block from injecting stuff
        if (!CanUseAbility(ent, comp.Host.Value))
            return false;

        // Make sure you can even hold the amount of chems you need
        if (requiredChemPoints > comp.ChemicalPointCap)
        {
            Popup.PopupEntity(Loc.GetString("cortical-borer-not-enough-chem-storage"), uid, uid, PopupType.Medium);
            return false;
        }

        // Make sure you have enough chems
        if (requiredChemPoints > comp.ChemicalPoints)
        {
            Popup.PopupEntity(Loc.GetString("cortical-borer-not-enough-chem"), uid, uid, PopupType.Medium);
            return false;
        }

        // no injecting things that don't have blood silly
        if (!TryComp<BloodstreamComponent>(comp.Host, out var blood))
            return false;

        var solution = new Solution();
        solution.AddReagent(chemicalPrototype.Reagent, chemAmount);

        // add the chemicals to the bloodstream of the host
        if (!_blood.TryAddToBloodstream((comp.Host.Value, blood), solution))
            return false;

        _admin.Add(LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(uid):actor} injected {chemAmount}u of {chemicalPrototype.Reagent:reagent}"
            + $" (severity: {chemicalPrototype.Severity}) into host {ToPrettyString(comp.Host.Value):target}");

        UpdateChemicals(ent, -requiredChemPoints);
        return true;
    }

    private void OnInjectReagentMessage(Entity<CorticalBorerComponent> ent,
        ref CorticalBorerDispenserInjectMessage message)
    {
        if (message.UiKey is not CorticalBorerDispenserUiKey.Key ||
            !CanUseDispenser(ent, message.Actor) ||
            !UI.IsUiOpen(ent.Owner, CorticalBorerDispenserUiKey.Key, ent.Owner))
            return;

        if (TryGetBorerChemical(message.ChemProtoId, out var chemProto))
            TryInjectHost(ent, chemProto, ent.Comp.InjectAmount);
    }

    private bool TryGetBorerChemical(string reagentId, [NotNullWhen(true)] out CorticalBorerChemicalPrototype? chemical)
    {
        foreach (var chem in _proto.EnumeratePrototypes<CorticalBorerChemicalPrototype>())
        {
            if (!chem.Reagent.Equals(reagentId))
                continue;

            chemical = chem;
            return true;
        }

        chemical = null;
        return false;
    }

    private void OnSetInjectAmountMessage(Entity<CorticalBorerComponent> ent,
        ref CorticalBorerDispenserSetInjectAmountMessage message)
    {
        if (message.UiKey is not CorticalBorerDispenserUiKey.Key ||
            !CanUseDispenser(ent, message.Actor) ||
            !UI.IsUiOpen(ent.Owner, CorticalBorerDispenserUiKey.Key, ent.Owner) ||
            message.CorticalBorerDispenserDispenseAmount == ent.Comp.InjectAmount ||
            message.CorticalBorerDispenserDispenseAmount is not (1 or 5 or 10 or 15 or 20 or 25 or 30 or 50 or 100))
            return;

        ent.Comp.InjectAmount = message.CorticalBorerDispenserDispenseAmount;
        UpdateUiState(ent);
    }

    private List<CorticalBorerDispenserItem> GetAllBorerChemicals(Entity<CorticalBorerComponent> ent)
    {
        var clones = new List<CorticalBorerDispenserItem>();
        foreach (var prototype in _proto.EnumeratePrototypes<CorticalBorerChemicalPrototype>())
        {
            if (!_proto.TryIndex(prototype.Reagent, out ReagentPrototype? proto))
                continue;

            var reagentId = proto.ID;
            var cost = prototype.Cost;
            var amount = ent.Comp.InjectAmount;
            var borerChemicals = ent.Comp.ChemicalPoints;
            var color = proto.SubstanceColor;

            clones.Add(new CorticalBorerDispenserItem(reagentId,
                cost,
                amount,
                borerChemicals,
                color));
        }

        return clones;
    }

    private void UpdateUiState(Entity<CorticalBorerComponent> ent)
    {
        var borerChemicals = GetAllBorerChemicals(ent);

        var state = new CorticalBorerDispenserBoundUserInterfaceState(borerChemicals, ent.Comp.InjectAmount);
        _userInterfaceSystem.SetUiState(ent.Owner, CorticalBorerDispenserUiKey.Key, state);
    }

    public bool TryToggleCheckBlood(Entity<CorticalBorerComponent> ent)
    {
        if (!TryComp<UserInterfaceComponent>(ent, out var uic))
            return false;

        if (!TryComp<HealthAnalyzerComponent>(ent, out var analyzer))
            return false;

        if (UI.IsUiOpen((ent, uic), HealthAnalyzerUiKey.Key, ent.Owner))
        {
            CloseCheckBlood(ent.Owner);
            return true;
        }

        if (ent.Comp.Host is not { } host || ent.Comp.ControllingHost ||
            TerminatingOrDeleted(host) || !HasComp<BloodstreamComponent>(host) ||
            !UI.TryOpenUi((ent, uic), HealthAnalyzerUiKey.Key, ent.Owner))
            return false;

        _analyzer.BeginAnalyzingEntity((ent.Owner, analyzer), host);
        return true;
    }

    private void StopCheckBlood(EntityUid borer)
    {
        if (TryComp<HealthAnalyzerComponent>(borer, out var analyzer) &&
            analyzer.ScannedEntity is { } patient)
            _analyzer.StopAnalyzingEntity((borer, analyzer), patient);
    }

    private void CloseCheckBlood(EntityUid borer)
    {
        UI.CloseUi(borer, HealthAnalyzerUiKey.Key);
        StopCheckBlood(borer);
    }

    protected override void OnInfestationEnded(Entity<CorticalBorerComponent> ent, EntityUid host,
        CorticalBorerInfestedComponent? infested)
    {
        CancelWillingHostRequest(ent.Owner);
        CloseCheckBlood(ent.Owner);

        if (ent.Comp.ControllingHost && infested is not null)
            EndControl((host, infested));
        else
            ent.Comp.ControllingHost = false;
    }

    public bool IsWillingHost(Entity<CorticalBorerComponent> borer, EntityUid host)
    {
        if (borer.Comp.Host != host)
            return false;

        if (!borer.Comp.ControllingHost)
            return _mind.TryGetMind(host, out var mind, out _) &&
                   borer.Comp.ConsentingHosts.Contains((host, mind));

        // The borer's temporary control must not substitute its own mind for the original host.
        return TryComp<CorticalBorerInfestedComponent>(host, out var infested) &&
               infested.Borer == borer && infested.OriginalMindId is { } original &&
               TryComp<MindComponent>(original, out var originalMind) &&
               originalMind.OwnedEntity is { } holder && infested.ControlContainer.Contains(holder) &&
               borer.Comp.ConsentingHosts.Contains((host, original));
    }

    public void TakeControlHost(Entity<CorticalBorerComponent> ent, CorticalBorerInfestedComponent infestedComp)
    {
        var (worm, comp) = ent;

        if (comp.Host is not { } host)
            return;

        // Make sure they aren't dead, would throw the worm into a ghost mode and just kill em
        if (TryComp<MobStateComponent>(host, out var mobState) &&
            mobState.CurrentState == MobState.Dead)
            return;

        // If host willing we remove time restriction for control body
        var willing = IsWillingHost(ent, host);
        if ((TryComp<MindContainerComponent>(host, out var mindContainer) &&
             mindContainer.HasMind ||
             HasComp<GhostRoleComponent>(host)) &&
            !willing)
            infestedComp.ControlTimeEnd = _timing.CurTime + comp.ControlDuration;
        else
            infestedComp.ControlTimeEnd = null;

        if (_mind.TryGetMind(worm, out var wormMind, out _))
            infestedComp.BorerMindId = wormMind;
        else
            return;

        EntityUid? hostMindHolder = null;

        if (_mind.TryGetMind(host, out var controlledMind, out _))
        {
            infestedComp.OriginalMindId =
                controlledMind; // Set this var here just in case somehow the mind changes from when the infestation started

            // Temporary entity to hold host's original mind while borer controls the host
            var mindHolder = Spawn(HostMindContainer, MapCoordinates.Nullspace);
            _metaData.SetEntityName(mindHolder, Name(host));

            if (!Container.Insert(mindHolder, infestedComp.ControlContainer))
            {
                QueueDel(mindHolder);
                return;
            }

            _mind.TransferTo(controlledMind, mindHolder);
            hostMindHolder = mindHolder;
        }
        else
        {
            infestedComp.OriginalMindId = null;
        }

        CancelWillingHostRequest(worm);
        CloseCheckBlood(worm);
        comp.ControllingHost = true;
        UI.CloseUi(worm, CorticalBorerDispenserUiKey.Key, worm);
        UI.CloseUi(worm, CorticalBorerForceSpeakUiKey.Key, worm);
        _mind.TransferTo(wormMind, host);

        if (TryComp<GhostRoleComponent>(worm, out var ghostRole))
        {
            _ghost.UnregisterGhostRole((worm,
                ghostRole)); // Prevent players from taking the worm role once mind isn't in the worm
        }

        // Add end control action
        if (Actions.AddAction(host, EndControlAction) is { } actionEnd)
            infestedComp.RemoveAbilities.Add(actionEnd);

        // Voluntary hosts should be able to end control from their mind holder while body is controlled.
        if (willing && hostMindHolder is { } dummy &&
            Actions.AddAction(dummy, EndControlAction, worm) is { } borerActionEnd)
            infestedComp.RemoveAbilities.Add(borerActionEnd);

        var str = $"{ToPrettyString(worm)} has taken control over {ToPrettyString(host)}";

        Log.Info(str);
        _admin.Add(LogType.Mind,
            LogImpact.Medium,
            $"{ToPrettyString(worm)} has taken control over {ToPrettyString(host)}");
        _chat.SendAdminAlert(str);
    }

    public void EndControl(Entity<CorticalBorerInfestedComponent> host, bool restoreBorerMind = true,
        EntityUid? revertingTo = null, EntityUid? detachedHolder = null)
    {
        var (infested, infestedComp) = host;

        if (!TryComp<CorticalBorerComponent>(infestedComp.Borer, out var borerComp))
            return;

        if (!borerComp.ControllingHost)
            return;

        borerComp.ControllingHost = false;

        // Remove all the actions set to remove
        foreach (var ability in infestedComp.RemoveAbilities)
        {
            if (!TryComp<ActionComponent>(ability, out var actionComp) || actionComp.AttachedEntity is not { } attached)
                continue;

            Actions.RemoveAction(attached, ability);
        }

        infestedComp.RemoveAbilities = []; // Clear out the list

        // Return the controller only for explicit release, not after an external mind transfer.
        if (restoreBorerMind && !TerminatingOrDeleted(infestedComp.BorerMindId) &&
            _mind.TryGetMind(infested, out var controllingMind, out _) &&
            controllingMind == infestedComp.BorerMindId)
        {
            _mind.TransferTo(controllingMind,
                _mind.TryGetMind(infestedComp.Borer, out _, out _) ? null : infestedComp.Borer.Owner);
        }

        // Only restore a mind that is still in our own holder. Never evict a new occupant.
        if (infestedComp.OriginalMindId is { } original && !TerminatingOrDeleted(original) &&
            TryComp<MindComponent>(original, out var originalMind) &&
            originalMind.OwnedEntity is { } holder &&
            (infestedComp.ControlContainer.Contains(holder) || holder == detachedHolder))
        {
            // A dying polymorph cannot receive a mind again; restore directly to its surviving original body.
            EntityUid? destination = TerminatingOrDeleted(infested) ? revertingTo : infested;
            if (destination is { } target && (TerminatingOrDeleted(target) || _mind.TryGetMind(target, out _, out _)))
                destination = null;

            _mind.TransferTo(original, destination);
            if (holder == detachedHolder && !TerminatingOrDeleted(holder))
                QueueDel(holder);
        }

        // Native MindAdded handles unregistering an occupied worm. Reopen only an empty role.
        if (!TerminatingOrDeleted(infestedComp.Borer.Owner) &&
            !_mind.TryGetMind(infestedComp.Borer, out _, out _) &&
            TryComp<GhostRoleComponent>(infestedComp.Borer, out var ghostRole))
            _ghost.RegisterGhostRole((infestedComp.Borer, ghostRole));

        infestedComp.ControlTimeEnd = null;
        foreach (var entity in infestedComp.ControlContainer.ContainedEntities.ToArray())
        {
            QueueDel(entity);
        }
    }

    private bool CanUseDispenser(Entity<CorticalBorerComponent> ent, EntityUid actor, bool opening = false)
        => actor == ent.Owner && !TerminatingOrDeleted(ent.Owner) &&
           ent.Comp.Host is { } host && !TerminatingOrDeleted(host) && !ent.Comp.ControllingHost &&
           TryComp<CorticalBorerInfestedComponent>(host, out var infested) && infested.Borer == ent &&
           (!opening || !HasBorerProtection(host));

    private void OnBorerUiAttempt(Entity<CorticalBorerComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is CorticalBorerDispenserUiKey.Key)
        {
            if (!CanUseDispenser(ent, args.Actor, opening: args.Message is OpenBoundInterfaceMessage))
                args.Cancel();

            return;
        }

        if (args.UiKey is HealthAnalyzerUiKey.Key)
        {
            if (args.Actor != ent.Owner || ent.Comp.Host is null || ent.Comp.ControllingHost)
                args.Cancel();

            return;
        }

        if (args.UiKey is not CorticalBorerForceSpeakUiKey.Key)
            return;

        // The native action opens and arms this one-use window; a raw UI-open request must not bypass its cooldown.
        if (args.Actor != ent.Owner ||
            !Actions.TryGetActionById(ent.Owner, ForceSpeakAction, out var action) ||
            action.Value.Comp.AttachedEntity != ent.Owner || !action.Value.Comp.Toggled)
            args.Cancel();
    }

    private void OnBorerUiOpened(EntityUid uid, CorticalBorerComponent comp, BoundUIOpenedEvent args)
    {
        if (args.UiKey is not CorticalBorerDispenserUiKey.Key)
            return;

        if (!CanUseDispenser((uid, comp), args.Actor, opening: true))
        {
            UI.CloseUi(uid, args.UiKey, args.Actor);
            return;
        }

        UpdateUiState((uid, comp));
    }

    private void OnBorerUiClosed(EntityUid uid, CorticalBorerComponent comp, BoundUIClosedEvent args)
    {
        if (args.Actor != uid)
            return;

        if (args.UiKey is HealthAnalyzerUiKey.Key)
            StopCheckBlood(uid);
        else if (args.UiKey is CorticalBorerForceSpeakUiKey.Key &&
                 Actions.TryGetActionById(uid, ForceSpeakAction, out var action))
            Actions.SetToggled(action.Value.AsNullable(), false);
    }

    private void OnForceSpeakMessage(Entity<CorticalBorerComponent> ent, ref CorticalBorerForceSpeakMessage args)
    {
        if (args.UiKey is not CorticalBorerForceSpeakUiKey.Key || args.Actor != ent.Owner ||
            !UI.IsUiOpen(ent.Owner, CorticalBorerForceSpeakUiKey.Key, ent.Owner) || string.IsNullOrWhiteSpace(args.Message))
            return;

        if (!TryGetHost(ent, out var host))
            return;

        if (!CanUseAbility(ent, host.Value))
            return;

        var message = args.Message.Trim();
        if (message.Length > ent.Comp.MaxForceSpeakLength)
            message = message[..ent.Comp.MaxForceSpeakLength];

        UI.CloseUi(ent.Owner, CorticalBorerForceSpeakUiKey.Key, ent.Owner);

        // The text belongs to the borer's player, but the speaker remains the host.
        if (!_actor.TryGetSession(ent.Owner, out var author) || author is null ||
            !_chatSystem.CanSendInGame(message, player: author))
            return;

        _chatSystem.TrySendInGameICMessage(host.Value,
            message,
            InGameICChatType.Speak,
            ChatTransmitRange.Normal,
            ignoreActionBlocker: true);

        _admin.Add(LogType.Action,
            LogImpact.Medium,
            $"{ToPrettyString(ent):actor} forced host {ToPrettyString(host.Value):target} to say: '{message}'");
    }

    public CorticalBorerWillingHostEui? AskForWillingHost(Entity<CorticalBorerComponent> borer)
    {
        if (TerminatingOrDeleted(borer) || !TryGetHost(borer, out var host) || borer.Comp.ControllingHost ||
            TerminatingOrDeleted(host.Value) || IsWillingHost(borer, host.Value) ||
            !TryComp<CorticalBorerInfestedComponent>(host.Value, out var infested) || infested.Borer != borer ||
            !_mind.TryGetMind(host.Value, out var hostMind, out _))
            return null;

        if (!_actor.TryGetSession(host.Value, out var session) || session is null ||
            session.AttachedEntity != host || !session.Channel.IsConnected)
            return null;

        CancelWillingHostRequest(borer.Owner);
        var request = new CorticalBorerWillingHostEui(borer, host.Value, hostMind, this);
        _willingHostRequests.Add(borer.Owner, request);
        _euiManager.OpenEui(request, session);
        return request;
    }

    internal bool IsCurrentWillingHostRequest(EntityUid borer, CorticalBorerWillingHostEui request)
        => _willingHostRequests.TryGetValue(borer, out var current) && current == request;

    internal void OnWillingHostRequestClosed(EntityUid borer, CorticalBorerWillingHostEui request)
    {
        if (IsCurrentWillingHostRequest(borer, request))
            _willingHostRequests.Remove(borer);
    }

    internal void CancelWillingHostRequest(EntityUid borer)
    {
        // Forget the old session before closing it, including its Closed callback.
        if (_willingHostRequests.Remove(borer, out var request))
            request.Close();
    }

    private void OnWillingHostDetached(PlayerDetachedEvent args)
    {
        if (TryComp<CorticalBorerInfestedComponent>(args.Entity, out var infested) &&
            TryComp<CorticalBorerComponent>(infested.Borer, out var borer) &&
            borer.Host == args.Entity)
            CancelWillingHostRequest(infested.Borer.Owner);
    }

    internal void HandleWillingHostChoice(Entity<CorticalBorerComponent> borer,
        EntityUid host, EntityUid requestedMind, CorticalBorerWillingHostEui request, bool accepted)
    {
        if (!IsCurrentWillingHostRequest(borer.Owner, request))
            return;

        _willingHostRequests.Remove(borer.Owner);
        if (TerminatingOrDeleted(borer) || TerminatingOrDeleted(host) ||
            borer.Comp.Host != host || borer.Comp.ControllingHost ||
            request.Player.AttachedEntity != host ||
            !TryComp<CorticalBorerInfestedComponent>(host, out var infested) || infested.Borer != borer ||
            IsWillingHost(borer, host))
            return;

        if (!_mind.TryGetMind(host, out var currentMind, out _) || currentMind != requestedMind)
            return;

        if (accepted)
        {
            borer.Comp.ConsentingHosts.Add((host, requestedMind));
            GetBorerRole(borer.Owner)?.WillingHosts.Add(host);
        }

        var msgKey = accepted ? "cortical-borer-willing-result-yes" : "cortical-borer-willing-result-no";
        Popup.PopupEntity(Loc.GetString(msgKey, ("host", Name(host))), borer, borer, PopupType.Medium);

        _admin.Add(LogType.Action,
            LogImpact.Medium,
            $"Host {ToPrettyString(host):target} {(accepted ? "accepted" : "declined")} voluntary submission for {ToPrettyString(borer):actor}");

        Dirty(borer);
    }

    private void OnObjectivesTextCollect(ref ObjectivesTextCollectEvent args)
    {
        var minds = new List<(EntityUid, string)>();
        var query = AllEntityQuery<MindComponent>();
        while (query.MoveNext(out var mindUid, out var mind))
        {
            if (!_roles.MindHasRole<CorticalBorerRoleComponent>((mindUid, mind), out _))
                continue;

            var name = mind.CharacterName;
            if (string.IsNullOrWhiteSpace(name))
                name = Name(mind.OwnedEntity ?? mindUid);

            minds.Add((mindUid, FormattedMessage.EscapeText(name)));
        }

        args.Add(Loc.GetString("cortical-borer-round-end-agent-name"), minds);
    }

    private CorticalBorerRoleComponent? GetBorerRole(EntityUid borer)
    {
        if (!_mind.TryGetMind(borer, out var mindId, out var mind) ||
            !_roles.MindHasRole<CorticalBorerRoleComponent>((mindId, mind), out var role))
            return null;

        return role.Value.Comp2;
    }

    private void OnSurgicallyRemoved(Entity<CorticalBorerComponent> ent, ref CorticalBorerSurgicallyRemovedEvent args)
    {
        _stun.TryAddParalyzeDuration(ent, TimeSpan.FromSeconds(6));
    }

    private void OnMindAdded(Entity<CorticalBorerComponent> ent, ref MindAddedMessage args)
    {
        if (!_mind.TryGetMind(ent, out var mindId, out var mindComp))
            return;

        EnsureBorerObjectives(mindId, mindComp, ent.Comp.Objectives);
    }

    private void OnMindRemoved(Entity<CorticalBorerComponent> ent, ref MindRemovedMessage args)
    {
        if (!ent.Comp.ControllingHost)
            TryEjectBorer(ent); // No storing them in hosts if you don't have a soul
    }

    private void OnRoleAdded(RoleAddedEvent args)
    {
        if (args.Mind.OwnedEntity is not { } ownedEntity ||
            !TryComp<CorticalBorerComponent>(ownedEntity, out var borer))
            return;

        EnsureBorerObjectives(args.MindId, args.Mind, borer.Objectives);
    }

    private void OnBeforeHostPolymorphed(Entity<CorticalBorerInfestedComponent> ent, ref BeforePolymorphedEvent args)
    {
        if (!TryComp<CorticalBorerComponent>(ent.Comp.Borer, out var borerComp) || borerComp.Host != ent.Owner)
            return;

        if (TerminatingOrDeleted(ent.Owner) &&
            TryComp<PolymorphedEntityComponent>(ent, out var polymorph) && polymorph.Reverted &&
            polymorph.Parent is { } parent && borerComp.ControllingHost)
            EndControl(ent, revertingTo: parent);

        if (TryEjectBorer((ent.Comp.Borer.Owner, borerComp), force: true))
            _admin.Add(LogType.Action, LogImpact.Low,
                $"{ToPrettyString(ent.Comp.Borer):actor} was ejected before host {ToPrettyString(ent):target} polymorphed");
    }

    private void OnHostParentChanged(Entity<CorticalBorerInfestedComponent> ent, ref EntParentChangedMessage args)
    {
        if (!TryComp<CorticalBorerComponent>(ent.Comp.Borer, out var borerComp) || borerComp.Host != ent.Owner)
            return;

        if (Transform(ent).MapID != MapId.Nullspace)
            return;

        _admin.Add(LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(ent.Comp.Borer):actor} was ejected because host {ToPrettyString(ent):target} moved to nullspace");

        TryEjectBorer((ent.Comp.Borer.Owner, borerComp), force: true);
    }

    private void OnBorerTerminating(Entity<CorticalBorerComponent> ent, ref EntityTerminatingEvent args)
    {
        CancelWillingHostRequest(ent.Owner);
        if (ent.Comp.Host is { } host)
            CompleteEjection(ent, host);
    }

    private void OnBorerShutdown(Entity<CorticalBorerComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Host is not { } host)
            return;

        if (TerminatingOrDeleted(ent.Owner))
            CompleteEjection(ent, host);
        else
            TryEjectBorer(ent, force: true);
    }

    private void OnBorerContainerRemoved(EntityUid uid, CorticalBorerComponent comp, EntGotRemovedFromContainerMessage args)
    {
        if (comp.Host is { } host && args.Container.Owner == host &&
            args.Container.ID == CorticalBorerInfestedComponent.InfestationContainerId)
            CompleteEjection((uid, comp), host);
    }

    public void HandleHostTerminating(Entity<CorticalBorerInfestedComponent> infected)
    {
        if (!TryComp<CorticalBorerComponent>(infected.Comp.Borer, out var borerComp) ||
            borerComp.Host != infected.Owner)
            return;

        // A remaining transform child will be deleted together with the host.
        TryEjectBorer((infected.Comp.Borer.Owner, borerComp), force: true);
    }

    private void EnsureBorerObjectives(EntityUid mindId, MindComponent mindComp, List<EntProtoId> objectives)
    {
        if (!mindComp.MindRoleContainer.ContainedEntities.Any(HasComp<CorticalBorerRoleComponent>))
            return;

        foreach (var objective in objectives)
        {
            if (mindComp.Objectives.Any(uid =>
                {
                    var objectiveProto = MetaData(uid).EntityPrototype;
                    return objectiveProto is not null && objectiveProto.ID == objective;
                }))
                continue;

            _mind.TryAddObjective(mindId, mindComp, objective);
        }
    }
}
