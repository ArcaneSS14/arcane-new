using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;
using Content.Arcane.Shared.Chemistry;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Emag.Systems;
using Content.Shared.Ghost.Components;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.UserInterface;
using Content.Shared.Wires;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Chemistry;

/// <summary>
/// Owns NanoChem's operator handoff, workspace, catalog policy and configuration authorization.
/// </summary>
public sealed partial class NanoChemSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ActivatableUISystem _activatable = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedWiresSystem _wires = default!;

    private const byte WorkspaceMessagesPerSecond = 24;
    private const byte SettingsMessagesPerSecond = 6;
    private static readonly TimeSpan InputWindow = TimeSpan.FromSeconds(1);
    private static readonly ProtoId<AccessLevelPrototype> ChemistryAccess = "Chemistry";
    private static readonly TimeSpan AccessCheckInterval = TimeSpan.FromMilliseconds(250);
    private readonly Dictionary<EntityUid, EntityUid> _operators = new();
    private readonly Dictionary<(ProtoId<NanoChemCatalogPrototype>, bool), CatalogIndex> _catalogs = new();
    private TimeSpan _nextAccessCheck;

    private sealed record CatalogIndex(HashSet<string> Reagents, HashSet<string> UsableReagents, HashSet<string> Groups,
        Dictionary<string, ReactionPrototype> Reactions);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NanoChemComponent, ActivatableUIOpenAttemptEvent>(OnActivate);
        SubscribeLocalEvent<NanoChemComponent, AttemptChangePanelEvent>(OnMaintenanceAttempt);
        SubscribeLocalEvent<NanoChemComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<NanoChemComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<NanoChemComponent, BoundUIClosedEvent>(OnClosed);
        SubscribeLocalEvent<NanoChemComponent, ComponentShutdown>(OnTerminalShutdown);
        SubscribeLocalEvent<NanoChemComponent, BoundUserInterfaceMessageAttempt>(OnUiAttempt);
        SubscribeLocalEvent<NanoChemComponent, NanoChemSaveWorkspaceMessage>(OnSaveWorkspace);
        SubscribeLocalEvent<NanoChemComponent, NanoChemSaveCatalogPositionMessage>(OnSaveCatalogPosition);
        SubscribeLocalEvent<NanoChemComponent, NanoChemSaveSettingsMessage>(OnSaveSettings);
        SubscribeLocalEvent<NanoChemComponent, NanoChemUnlockedEvent>(OnUnlocked);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnOpened(Entity<NanoChemComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!Equals(args.UiKey, NanoChemUiKey.Key))
            return;

        _operators[ent.Owner] = args.Actor;
        if (TryComp<ActivatableUIComponent>(ent.Owner, out var activation) && activation.CurrentSingleUser != args.Actor)
            _activatable.SetCurrentSingleUser(ent.Owner, args.Actor, activation);

        var state = EnsureComp<NanoChemServerComponent>(ent.Owner);
        var unlocked = IsUnlocked(ent.Owner);
        state.Session = state.Session == uint.MaxValue ? 1 : state.Session + 1;
        state.InputWindowEnds = default;
        state.Workspace = SanitizeWorkspace(state.Workspace, GetCatalog(ent.Comp.Catalog, unlocked));
        PublishState(ent, state, args.Actor, CanEditSettings(args.Actor, unlocked), unlocked);
    }

    private void OnClosed(Entity<NanoChemComponent> ent, ref BoundUIClosedEvent args)
    {
        if (Equals(args.UiKey, NanoChemUiKey.Key) &&
            _operators.TryGetValue(ent.Owner, out var actor) && actor == args.Actor)
            _operators.Remove(ent.Owner);
    }

    private void OnTerminalShutdown(Entity<NanoChemComponent> ent, ref ComponentShutdown args)
        => _operators.Remove(ent.Owner);

    private void OnUnlocked(Entity<NanoChemComponent> ent, ref NanoChemUnlockedEvent args)
    {
        if (_operators.TryGetValue(ent.Owner, out var actor) &&
            TryComp<NanoChemServerComponent>(ent.Owner, out var server))
            PublishState(ent, server, actor, canEdit: true, unlocked: true);
    }

    private void OnActivate(EntityUid uid, NanoChemComponent component, ActivatableUIOpenAttemptEvent args)
    {
        if (!CanOperate(uid, args.User))
            args.Cancel();
    }

    private void OnMaintenanceAttempt(Entity<NanoChemComponent> ent, ref AttemptChangePanelEvent args)
    {
        if (args.User is { } actor && (!HasChemistryAccess(actor) || !args.Open && _power.IsPowered(ent.Owner)))
            args.Cancelled = true;
    }

    private void OnPowerChanged(Entity<NanoChemComponent> ent, ref PowerChangedEvent args)
    {
        if (args.Powered && TryComp<WiresPanelComponent>(ent.Owner, out var panel) && _wires.IsPanelOpen((ent.Owner, panel)))
            _wires.TogglePanel(ent.Owner, panel, open: false);
    }

    private void OnUiAttempt(Entity<NanoChemComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (!Equals(args.UiKey, NanoChemUiKey.Key) || args.Message is not OpenBoundInterfaceMessage)
            return;

        if (!CanOperate(ent.Owner, args.Actor) ||
            _operators.TryGetValue(ent.Owner, out var actor) && actor != args.Actor)
            args.Cancel();
    }

    private bool CanOperate(EntityUid terminal, EntityUid actor) =>
        Transform(terminal).Anchored && _power.IsPowered(terminal) && !_wires.IsPanelOpen(terminal) &&
        !HasComp<GhostComponent>(actor) && _blocker.CanInteract(actor, terminal) && _blocker.CanComplexInteract(actor);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_operators.Count == 0 || _timing.CurTime < _nextAccessCheck)
            return;

        // Access can come from worn or held IDs, nested PDA slots and dynamic access providers.
        // Re-evaluate only active terminals, on bounded cadence, and publish only actual changes.
        _nextAccessCheck = _timing.CurTime + AccessCheckInterval;
        foreach (var (uid, actor) in _operators)
        {
            if (!TryComp<NanoChemComponent>(uid, out var terminal) ||
                !TryComp<NanoChemServerComponent>(uid, out var server) ||
                !_ui.IsUiOpen(uid, NanoChemUiKey.Key, actor))
            {
                _operators.Remove(uid);
                continue;
            }

            if (!TryComp<ActorComponent>(actor, out var connection) ||
                connection.PlayerSession.Status == SessionStatus.Disconnected || !CanOperate(uid, actor))
            {
                _ui.CloseUi(uid, NanoChemUiKey.Key, actor);
                _operators.Remove(uid);
                continue;
            }

            var unlocked = IsUnlocked(uid);
            if (server.PublishedUnlocked != unlocked)
                server.Workspace = SanitizeWorkspace(server.Workspace, GetCatalog(terminal.Catalog, unlocked));
            PublishState((uid, terminal), server, actor, CanEditSettings(actor, unlocked), unlocked);
        }
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _catalogs.Clear();
        var terminals = EntityQueryEnumerator<NanoChemComponent, NanoChemServerComponent>();
        while (terminals.MoveNext(out var uid, out var terminal, out var server))
            server.Workspace = SanitizeWorkspace(server.Workspace, GetCatalog(terminal.Catalog, IsUnlocked(uid)));
    }

    private bool CanEditSettings(EntityUid actor, bool unlocked) => unlocked || HasChemistryAccess(actor);

    private bool HasChemistryAccess(EntityUid actor) => _access.FindAccessTags(actor).Contains(ChemistryAccess);

    private bool IsUnlocked(EntityUid terminal) => _emag.CheckFlag(terminal, EmagType.Interaction);

    private bool TryGetOperatorState(EntityUid terminal, EntityUid actor, Enum key, uint session,
        [NotNullWhen(true)] out NanoChemServerComponent? state)
    {
        if (!Equals(key, NanoChemUiKey.Key) || !_operators.TryGetValue(terminal, out var @operator) ||
            @operator != actor || !_ui.IsUiOpen(terminal, NanoChemUiKey.Key, actor) ||
            !TryComp(terminal, out state) || state.Session != session)
        {
            state = null;
            return false;
        }

        return true;
    }

    private void OnSaveSettings(Entity<NanoChemComponent> ent, ref NanoChemSaveSettingsMessage args)
    {
        if (!TryGetOperatorState(ent.Owner, args.Actor, args.UiKey, args.Session, out var state) ||
            !AllowInput(state, settings: true) || !CanOperate(ent.Owner, args.Actor))
            return;

        var unlocked = IsUnlocked(ent.Owner);
        var canEdit = CanEditSettings(args.Actor, unlocked);
        if (canEdit && args.Settings.IsValid)
            state.Settings = args.Settings;

        if (!PublishState(ent, state, args.Actor, canEdit, unlocked))
        {
            _ui.ServerSendUiMessage(ent.Owner, NanoChemUiKey.Key,
                new NanoChemSettingsAcknowledgedMessage(state.Session, state.Settings, canEdit), args.Actor);
        }
    }

    private bool AllowInput(NanoChemServerComponent state, bool settings = false)
    {
        var now = _timing.CurTime;
        if (state.InputWindowEnds <= now)
        {
            state.InputWindowEnds = now + InputWindow;
            state.WorkspaceMessages = 0;
            state.SettingsMessages = 0;
        }

        if (settings)
        {
            if (state.SettingsMessages >= SettingsMessagesPerSecond)
                return false;
            state.SettingsMessages++;
        }
        else
        {
            if (state.WorkspaceMessages >= WorkspaceMessagesPerSecond)
                return false;
            state.WorkspaceMessages++;
        }

        return true;
    }

    private void OnSaveCatalogPosition(Entity<NanoChemComponent> ent, ref NanoChemSaveCatalogPositionMessage args)
    {
        if (!TryGetOperatorState(ent.Owner, args.Actor, args.UiKey, args.Session, out var state) ||
            !AllowInput(state) || !CanOperate(ent.Owner, args.Actor) || !ValidQuery(args.Query) ||
            args.Offset is < 0 or > NanoChemWorkspace.MaximumCatalogOffset)
            return;

        var index = GetCatalog(ent.Comp.Catalog, IsUnlocked(ent.Owner));
        var reagent = Known(index, args.Reagent) ? args.Reagent : null;
        if (state.Workspace.CatalogQuery == args.Query && state.Workspace.CatalogOffset == args.Offset &&
            state.Workspace.CatalogReagent == reagent)
            return;

        state.Workspace = state.Workspace with
        {
            CatalogQuery = args.Query,
            CatalogOffset = args.Offset,
            CatalogReagent = reagent,
        };
    }

    private void OnSaveWorkspace(Entity<NanoChemComponent> ent, ref NanoChemSaveWorkspaceMessage args)
    {
        if (!TryGetOperatorState(ent.Owner, args.Actor, args.UiKey, args.Session, out var state) ||
            !AllowInput(state) || !CanOperate(ent.Owner, args.Actor) ||
            args.Workspace is not { } work || !Enum.IsDefined(work.Tab) ||
            work.Orders == null || work.Orders.Length > NanoChemWorkspace.MaximumOrders ||
            work.Routes == null || work.Routes.Length > NanoChemWorkspace.MaximumRoutes ||
            work.Favorites == null || work.Favorites.Length > NanoChemWorkspace.MaximumFavorites ||
            !ValidQuery(work.CatalogQuery) ||
            work.Stage?.Length > NanoChemWorkspace.MaximumText || work.Group?.Length > NanoChemWorkspace.MaximumText ||
            work.CatalogOffset is < 0 or > NanoChemWorkspace.MaximumCatalogOffset ||
            work.Vessel is < 0 or > NanoChemWorkspace.VesselCount)
            return;

        var index = GetCatalog(ent.Comp.Catalog, IsUnlocked(ent.Owner));
        var orderIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var order in work.Orders)
        {
            if (order.Hundredths is < 1 or > NanoChemWorkspace.MaximumHundredths ||
                !Known(index, order.Reagent) || !orderIds.Add(order.Reagent))
                return;
        }

        var clean = SanitizeWorkspace(work, index, cleanOrders: false);
        var previous = state.Workspace;
        if ((clean with { Orders = previous.Orders, Routes = previous.Routes, Favorites = previous.Favorites }) == previous &&
            clean.Orders.AsSpan().SequenceEqual(previous.Orders) && clean.Routes.AsSpan().SequenceEqual(previous.Routes) &&
            clean.Favorites.AsSpan().SequenceEqual(previous.Favorites))
            return;

        state.Workspace = clean;
    }

    private static NanoChemWorkspace SanitizeWorkspace(NanoChemWorkspace work, CatalogIndex index, bool cleanOrders = true)
    {
        var validGroup = work.Group == null || index.Groups.Contains(work.Group);
        var synthesis = Known(index, work.SynthesisReagent) ? work.SynthesisReagent : null;
        return work with
        {
            CatalogQuery = ValidQuery(work.CatalogQuery) ? work.CatalogQuery : string.Empty,
            Group = validGroup ? work.Group : null,
            CatalogOffset = validGroup ? work.CatalogOffset : 0,
            CatalogReagent = Known(index, work.CatalogReagent) ? work.CatalogReagent : null,
            SynthesisReagent = synthesis,
            Stage = synthesis != null && ValidStage(work.Stage, index) ? work.Stage : null,
            Orders = cleanOrders ? work.Orders.Where(order => Known(index, order.Reagent)).ToArray() : work.Orders,
            Routes = work.Routes.Where(route => Known(index, route.Reagent) && Makes(index, route))
                .DistinctBy(route => route.Reagent).ToArray(),
            Favorites = work.Favorites.Where(id => Known(index, id)).Distinct(StringComparer.Ordinal).ToArray(),
        };
    }

    private static bool ValidQuery([NotNullWhen(true)] string? value)
    {
        if (value is not { Length: <= NanoChemWorkspace.MaximumText })
            return false;

        foreach (var rune in value.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format)
                return false;
        }
        return true;
    }

    private static bool ValidStage(string? stage, CatalogIndex index)
    {
        if (stage == null)
            return true;
        if (stage.StartsWith("stage-", StringComparison.Ordinal))
            return int.TryParse(stage.AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
                value is >= 0 and <= NanoChemWorkspace.MaximumStage;
        return stage.StartsWith("stock-", StringComparison.Ordinal) && index.UsableReagents.Contains(stage[6..]);
    }

    private static bool Known(CatalogIndex index, string? id)
        => id is { Length: > 0 and <= NanoChemWorkspace.MaximumText } && index.Reagents.Contains(id);

    private static bool Makes(CatalogIndex index, NanoChemRoute route)
        => route.Reaction is { Length: > 0 and <= NanoChemWorkspace.MaximumText } &&
            index.Reactions.TryGetValue(route.Reaction, out var reaction) &&
            reaction.Products.TryGetValue(new ProtoId<ReagentPrototype>(route.Reagent), out var amount) && amount > 0;

    private CatalogIndex GetCatalog(ProtoId<NanoChemCatalogPrototype> id, bool unlocked)
    {
        if (_catalogs.TryGetValue((id, unlocked), out var index))
            return index;

        var reagents = new HashSet<string>(StringComparer.Ordinal);
        var usable = new HashSet<string>(StringComparer.Ordinal);
        var groups = new HashSet<string>(StringComparer.Ordinal);
        var recipes = new Dictionary<string, ReactionPrototype>(StringComparer.Ordinal);
        if (_prototypes.TryIndex(id, out var catalog))
        {
            foreach (var reagent in _prototypes.EnumeratePrototypes<ReagentPrototype>())
            {
                if (catalog.IsRestricted(reagent, unlocked))
                    continue;

                usable.Add(reagent.ID);
                if (catalog.ExcludedProductGroups.Contains(reagent.Group))
                    continue;

                reagents.Add(reagent.ID);
                groups.Add(reagent.Group.Id);
            }

            foreach (var reaction in catalog.GetRecipes(_prototypes, unlocked))
                recipes.Add(reaction.ID, reaction);
        }

        index = new CatalogIndex(reagents, usable, groups, recipes);
        return _catalogs[(id, unlocked)] = index;
    }

    private bool PublishState(Entity<NanoChemComponent> ent, NanoChemServerComponent server, EntityUid actor, bool canEdit, bool unlocked)
    {
        if (_ui.TryGetUiState<NanoChemUiState>(ent.Owner, NanoChemUiKey.Key, out var previous) &&
            previous.Session == server.Session && previous.Catalog == ent.Comp.Catalog && server.PublishedUnlocked == unlocked)
        {
            if (server.PublishedCanEdit == canEdit && server.PublishedSettings == server.Settings)
                return false;

            server.PublishedCanEdit = canEdit;
            server.PublishedSettings = server.Settings;
            _ui.ServerSendUiMessage(ent.Owner, NanoChemUiKey.Key,
                new NanoChemSettingsAcknowledgedMessage(server.Session, server.Settings, canEdit), actor);
            return true;
        }

        server.PublishedCanEdit = canEdit;
        server.PublishedUnlocked = unlocked;
        server.PublishedSettings = server.Settings;
        _ui.SetUiState(ent.Owner, NanoChemUiKey.Key,
            new NanoChemUiState(ent.Comp.Catalog, unlocked, server.Workspace, server.Settings, canEdit, server.Session));
        return true;
    }
}
