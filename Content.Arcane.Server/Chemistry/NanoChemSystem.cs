using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Content.Arcane.Shared.Chemistry;
using Content.Shared.ActionBlocker;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Emag.Systems;
using Content.Shared.Ghost.Components;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.UserInterface;
using Content.Shared.Wires;
using Content.Trauma.Common.Reagents;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Chemistry;

/// <summary>
/// Owns NanoChem's operator handoff, workspace, catalog policy and configuration authorization.
/// </summary>
public sealed partial class NanoChemSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private ActivatableUISystem _activatable = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private NanoChemMaintenanceSystem _maintenance = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedWiresSystem _wires = default!;

    private const byte WorkspaceMessagesPerSecond = 24;
    private const byte SettingsMessagesPerSecond = 6;
    private static readonly TimeSpan InputWindow = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan AccessCheckInterval = TimeSpan.FromMilliseconds(250);
    private readonly Dictionary<EntityUid, EntityUid> _operators = new();
    private readonly Dictionary<(ProtoId<NanoChemCatalogPrototype>, bool), CatalogIndex> _catalogs = new();
    private TimeSpan _nextAccessCheck;

    private sealed record CatalogIndex(HashSet<string> Reagents, HashSet<string> Products,
        HashSet<string> UsableReagents, HashSet<string> Groups,
        Dictionary<string, ReactionPrototype> Reactions);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NanoChemComponent, ActivatableUIOpenAttemptEvent>(OnActivate);
        SubscribeLocalEvent<NanoChemComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<NanoChemComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<NanoChemComponent, BoundUIClosedEvent>(OnClosed);
        SubscribeLocalEvent<NanoChemComponent, ComponentShutdown>(OnTerminalShutdown);
        SubscribeLocalEvent<NanoChemComponent, BoundUserInterfaceMessageAttempt>(OnUiAttempt);
        SubscribeLocalEvent<NanoChemComponent, NanoChemRequestSnapshotMessage>(OnRequestSnapshot);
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
        state.SnapshotSent = false;
        state.SnapshotRequested = false;
        state.Workspace = SanitizeWorkspace(state.Workspace, GetCatalog(ent.Comp.Catalog, unlocked));
        // Replicate an opaque token, not another player's saved workspace. The operator requests the
        // snapshot only after the client BUI is open and ready for the directed payload.
        _ui.SetUiState(ent.Owner, NanoChemUiKey.Key, new NanoChemUiSession(state.Session));
    }

    private void OnRequestSnapshot(Entity<NanoChemComponent> ent, ref NanoChemRequestSnapshotMessage args)
    {
        if (!TryGetOperatorState(ent.Owner, args.Actor, args.UiKey, args.Session, out var state) ||
            !CanOperate(ent.Owner, args.Actor))
            return;

        state.SnapshotRequested = true;
        var unlocked = IsUnlocked(ent.Owner);
        TrySendRequestedSnapshot(ent, state, args.Actor, CanEditSettings(args.Actor, unlocked), unlocked);
    }

    private bool TrySendRequestedSnapshot(Entity<NanoChemComponent> ent, NanoChemServerComponent state, EntityUid actor,
        bool canEdit, bool unlocked)
    {
        if (!state.SnapshotRequested || _timing.CurTime < state.NextSnapshot)
            return false;

        // A BUI can be recreated after player reattachment even if its server session has not changed.
        // Coalesce duplicate requests and enforce a per-terminal cadence across reopenings.
        state.SnapshotRequested = false;
        state.NextSnapshot = _timing.CurTime + AccessCheckInterval;
        return PublishState(ent, state, actor, canEdit, unlocked, forceSnapshot: true);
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
            if (server.SnapshotSent && (server.PublishedUnlocked != unlocked || server.PublishedCatalog != terminal.Catalog))
                server.Workspace = SanitizeWorkspace(server.Workspace, GetCatalog(terminal.Catalog, unlocked));
            var canEdit = CanEditSettings(actor, unlocked);
            if (!TrySendRequestedSnapshot((uid, terminal), server, actor, canEdit, unlocked))
                PublishState((uid, terminal), server, actor, canEdit, unlocked);
        }
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<NanoChemCatalogPrototype>() && !args.WasModified<ReactionPrototype>() &&
            !args.WasModified<ReagentPrototype>() && !args.WasModified<ReagentGroupPrototype>())
            return;

        _catalogs.Clear();
        var terminals = EntityQueryEnumerator<NanoChemComponent, NanoChemServerComponent>();
        while (terminals.MoveNext(out var uid, out var terminal, out var server))
        {
            var unlocked = IsUnlocked(uid);
            server.Workspace = SanitizeWorkspace(server.Workspace, GetCatalog(terminal.Catalog, unlocked));
            if (server.SnapshotSent && _operators.TryGetValue(uid, out var actor) &&
                _ui.IsUiOpen(uid, NanoChemUiKey.Key, actor) && CanOperate(uid, actor))
                PublishState((uid, terminal), server, actor, CanEditSettings(actor, unlocked), unlocked, forceSnapshot: true);
        }
    }

    private bool CanEditSettings(EntityUid actor, bool unlocked) => unlocked || _maintenance.HasChemistryAccess(actor);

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
        if (!TryGetOperatorState(ent.Owner, args.Actor, args.UiKey, args.Session, out var state))
            return;

        var allowed = AllowInput(state, settings: true);
        if (!allowed)
        {
            // Recover the legitimate editor without answering every throttled packet.
            if (state.SettingsLimitNotified)
                return;
            state.SettingsLimitNotified = true;
        }

        if (!CanOperate(ent.Owner, args.Actor))
            return;

        var unlocked = IsUnlocked(ent.Owner);
        var canEdit = CanEditSettings(args.Actor, unlocked);
        if (allowed && canEdit && args.Settings.IsValid)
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
            state.SettingsLimitNotified = false;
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
            !AllowInput(state) || !CanOperate(ent.Owner, args.Actor) || !NanoChemWorkspace.IsValidCatalogQuery(args.Query) ||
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
            work.Stage?.Length > NanoChemWorkspace.MaximumText || work.Group?.Length > NanoChemWorkspace.MaximumText ||
            work.CatalogOffset is < 0 or > NanoChemWorkspace.MaximumCatalogOffset ||
            work.Vessel is < 0 or > NanoChemWorkspace.VesselCount)
            return;

        var previous = state.Workspace;
        // An identical message cannot alter authority; avoid rebuilding sanitized collections for it.
        if (SameWorkspace(work, previous))
            return;

        var index = GetCatalog(ent.Comp.Catalog, IsUnlocked(ent.Owner));
        var orderIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var order in work.Orders)
        {
            if (order.Hundredths is < 1 or > NanoChemWorkspace.MaximumHundredths ||
                !KnownProduct(index, order.Reagent) || !orderIds.Add(order.Reagent))
                return;
        }

        var clean = SanitizeWorkspace(work, index, cleanOrders: false);
        if (!SameWorkspace(clean, previous))
            state.Workspace = clean;
    }

    private static bool SameWorkspace(NanoChemWorkspace left, NanoChemWorkspace right)
        => left.Tab == right.Tab && left.CatalogQuery == right.CatalogQuery && left.Group == right.Group &&
            left.CatalogOffset == right.CatalogOffset && left.CatalogReagent == right.CatalogReagent &&
            left.SynthesisReagent == right.SynthesisReagent && left.Stage == right.Stage &&
            left.Dispenser == right.Dispenser && left.ChemMaster == right.ChemMaster && left.Vessel == right.Vessel &&
            left.Orders.AsSpan().SequenceEqual(right.Orders) && left.Routes.AsSpan().SequenceEqual(right.Routes) &&
            left.Favorites.AsSpan().SequenceEqual(right.Favorites);

    private static NanoChemWorkspace SanitizeWorkspace(NanoChemWorkspace work, CatalogIndex index, bool cleanOrders = true)
    {
        var query = NanoChemWorkspace.SanitizeCatalogQuery(work.CatalogQuery);
        var validGroup = work.Group == null || index.Groups.Contains(work.Group);
        var synthesis = Known(index, work.SynthesisReagent) ? work.SynthesisReagent : null;
        return work with
        {
            CatalogQuery = query,
            Group = validGroup ? work.Group : null,
            CatalogOffset = validGroup && query == work.CatalogQuery ? work.CatalogOffset : 0,
            CatalogReagent = Known(index, work.CatalogReagent) ? work.CatalogReagent : null,
            SynthesisReagent = synthesis,
            Stage = synthesis != null && ValidStage(work.Stage, index) ? work.Stage : null,
            Orders = cleanOrders ? work.Orders.Where(order => KnownProduct(index, order.Reagent)).ToArray() : work.Orders,
            Routes = work.Routes.Where(route => Known(index, route.Reagent) && Makes(index, route))
                .DistinctBy(route => route.Reagent).ToArray(),
            Favorites = work.Favorites.Where(id => Known(index, id)).Distinct(StringComparer.Ordinal).ToArray(),
        };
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

    private static bool KnownProduct(CatalogIndex index, string? id)
        => id is { Length: > 0 and <= NanoChemWorkspace.MaximumText } && index.Products.Contains(id);

    private static bool Makes(CatalogIndex index, NanoChemRoute route)
        => route.Reaction is { Length: > 0 and <= NanoChemWorkspace.MaximumText } &&
            index.Reactions.TryGetValue(route.Reaction, out var reaction) &&
            reaction.Products.TryGetValue(new ProtoId<ReagentPrototype>(route.Reagent), out var amount) && amount > 0;

    private CatalogIndex GetCatalog(ProtoId<NanoChemCatalogPrototype> id, bool unlocked)
    {
        if (_catalogs.TryGetValue((id, unlocked), out var index))
            return index;

        var reagents = new HashSet<string>(StringComparer.Ordinal);
        var products = new HashSet<string>(StringComparer.Ordinal);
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
            {
                recipes.Add(reaction.ID, reaction);
                foreach (var (product, amount) in reaction.Products)
                    if (amount > 0 && reagents.Contains(product.Id))
                        products.Add(product.Id);
            }
        }

        index = new CatalogIndex(reagents, products, usable, groups, recipes);
        return _catalogs[(id, unlocked)] = index;
    }

    private bool PublishState(Entity<NanoChemComponent> ent, NanoChemServerComponent server, EntityUid actor, bool canEdit,
        bool unlocked, bool forceSnapshot = false)
    {
        if (!server.SnapshotSent && !forceSnapshot)
            return false;

        if (forceSnapshot || server.PublishedCatalog != ent.Comp.Catalog || server.PublishedUnlocked != unlocked)
        {
            server.SnapshotSent = true;
            server.PublishedCatalog = ent.Comp.Catalog;
            server.PublishedCanEdit = canEdit;
            server.PublishedUnlocked = unlocked;
            server.PublishedSettings = server.Settings;
            _ui.ServerSendUiMessage(ent.Owner, NanoChemUiKey.Key,
                new NanoChemUiState(ent.Comp.Catalog, unlocked, server.Workspace, server.Settings, canEdit, server.Session), actor);
            return true;
        }

        if (server.PublishedCanEdit == canEdit && server.PublishedSettings == server.Settings)
            return false;

        server.PublishedCanEdit = canEdit;
        server.PublishedSettings = server.Settings;
        _ui.ServerSendUiMessage(ent.Owner, NanoChemUiKey.Key,
            new NanoChemSettingsAcknowledgedMessage(server.Session, server.Settings, canEdit), actor);
        return true;
    }
}
