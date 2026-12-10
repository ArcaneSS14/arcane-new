using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._Arcane.Chemistry;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Emag.Systems;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Chemistry;

/// <summary>
/// Owns NanoChem's operator handoff, workspace, catalog policy and configuration authorization.
/// </summary>
public sealed partial class NanoChemSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private static readonly ProtoId<AccessLevelPrototype> ChemistryAccess = "Chemistry";
    private static readonly TimeSpan AccessCheckInterval = TimeSpan.FromMilliseconds(250);
    private readonly Dictionary<EntityUid, EntityUid> _operators = new();
    private readonly Dictionary<(ProtoId<NanoChemCatalogPrototype>, bool), CatalogIndex> _catalogs = new();
    private TimeSpan _nextAccessCheck;

    private sealed record CatalogIndex(HashSet<string> Reagents, Dictionary<string, ReactionPrototype> Reactions);

    public override void Initialize()
    {
        base.Initialize();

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
        var state = EnsureComp<NanoChemServerComponent>(ent.Owner);
        state.Session = state.Session == uint.MaxValue ? 1 : state.Session + 1;
        PublishState(ent, state, CanEdit(args.Actor), IsUnlocked(ent.Owner));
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
            PublishState(ent, server, CanEdit(actor), unlocked: true);
    }

    private void OnUiAttempt(Entity<NanoChemComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (Equals(args.UiKey, NanoChemUiKey.Key) && args.Message is OpenBoundInterfaceMessage &&
            _operators.TryGetValue(ent.Owner, out var actor) && actor != args.Actor)
            args.Cancel();
    }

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
            if (TryComp<NanoChemComponent>(uid, out var terminal) &&
                TryComp<NanoChemServerComponent>(uid, out var server) &&
                _ui.IsUiOpen(uid, NanoChemUiKey.Key, actor))
                PublishState((uid, terminal), server, CanEdit(actor), IsUnlocked(uid));
        }
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args) => _catalogs.Clear();

    private bool CanEdit(EntityUid actor) => _access.FindAccessTags(actor).Contains(ChemistryAccess);

    private bool IsUnlocked(EntityUid terminal) => _emag.CheckFlag(terminal, EmagType.Interaction);

    private bool TryGetOperatorState(EntityUid terminal, EntityUid actor, Enum key, uint session,
        [NotNullWhen(true)] out NanoChemServerComponent? state)
    {
        if (!Equals(key, NanoChemUiKey.Key) || !_operators.TryGetValue(terminal, out var @operator) ||
            @operator != actor || !_ui.IsUiOpen(terminal, NanoChemUiKey.Key, actor) ||
            _ui.GetActors(terminal, NanoChemUiKey.Key).Count() != 1 ||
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

        var canEdit = CanEdit(args.Actor);
        if (canEdit && args.Settings.IsValid)
            state.Settings = args.Settings;

        if (!PublishState(ent, state, canEdit, IsUnlocked(ent.Owner)))
        {
            _ui.ServerSendUiMessage(ent.Owner, NanoChemUiKey.Key,
                new NanoChemSettingsAcknowledgedMessage(state.Session, state.Settings, canEdit), args.Actor);
        }
    }

    private void OnSaveCatalogPosition(Entity<NanoChemComponent> ent, ref NanoChemSaveCatalogPositionMessage args)
    {
        if (!TryGetOperatorState(ent.Owner, args.Actor, args.UiKey, args.Session, out var state) ||
            args.Query is not { Length: <= NanoChemWorkspace.MaximumText } ||
            args.Offset is < 0 or > NanoChemWorkspace.MaximumCatalogOffset)
            return;

        var index = GetCatalog(ent.Comp.Catalog, IsUnlocked(ent.Owner));
        var reagent = Known(index, args.Reagent) ? args.Reagent : null;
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
            args.Workspace is not { } work || !Enum.IsDefined(work.Tab) ||
            work.Orders == null || work.Orders.Length > NanoChemWorkspace.MaximumOrders ||
            work.Routes == null || work.Routes.Length > NanoChemWorkspace.MaximumRoutes ||
            work.Favorites == null || work.Favorites.Length > NanoChemWorkspace.MaximumFavorites ||
            work.CatalogQuery is not { Length: <= NanoChemWorkspace.MaximumText } ||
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

        state.Workspace = work with
        {
            CatalogReagent = Known(index, work.CatalogReagent) ? work.CatalogReagent : null,
            SynthesisReagent = Known(index, work.SynthesisReagent) ? work.SynthesisReagent : null,
            Routes = work.Routes.Where(route => Known(index, route.Reagent) && Makes(index, route))
                .DistinctBy(route => route.Reagent).ToArray(),
            Favorites = work.Favorites.Where(id => Known(index, id)).Distinct(StringComparer.Ordinal).ToArray(),
        };
    }

    private static bool Known(CatalogIndex index, string? id)
        => id is { Length: > 0 and <= NanoChemWorkspace.MaximumText } && index.Reagents.Contains(id);

    private static bool Makes(CatalogIndex index, NanoChemRoute route)
        => route.Reaction is { Length: > 0 and <= NanoChemWorkspace.MaximumText } &&
            index.Reactions.TryGetValue(route.Reaction, out var reaction) &&
            reaction.Products.ContainsKey(new ProtoId<ReagentPrototype>(route.Reagent));

    private CatalogIndex GetCatalog(ProtoId<NanoChemCatalogPrototype> id, bool unlocked)
    {
        if (_catalogs.TryGetValue((id, unlocked), out var index))
            return index;

        index = _prototypes.TryIndex(id, out var catalog)
            ? new CatalogIndex(catalog.GetReagents(_prototypes, unlocked).Select(reagent => reagent.ID).ToHashSet(StringComparer.Ordinal),
                catalog.GetRecipes(_prototypes, unlocked).ToDictionary(reaction => reaction.ID, StringComparer.Ordinal))
            : new CatalogIndex(new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, ReactionPrototype>(StringComparer.Ordinal));
        return _catalogs[(id, unlocked)] = index;
    }

    private bool PublishState(Entity<NanoChemComponent> ent, NanoChemServerComponent server, bool canEdit, bool unlocked)
    {
        if (_ui.TryGetUiState<NanoChemUiState>(ent.Owner, NanoChemUiKey.Key, out var previous) &&
            previous.Session == server.Session && previous.Catalog == ent.Comp.Catalog &&
            previous.ShowRestricted == unlocked && previous.Settings == server.Settings &&
            previous.CanEditSettings == canEdit)
            return false;

        _ui.SetUiState(ent.Owner, NanoChemUiKey.Key,
            new NanoChemUiState(ent.Comp.Catalog, unlocked, server.Workspace, server.Settings, canEdit, server.Session));
        return true;
    }
}
