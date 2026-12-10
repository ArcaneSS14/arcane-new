using System.Linq;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Emag.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Arcane.Chemistry;

/// <summary>
/// Authorizes operators and publishes the licensed or unlocked catalog together with shared terminal state.
/// </summary>
public sealed partial class NanoChemSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private static readonly ProtoId<AccessLevelPrototype> ChemistryAccess = "Chemistry";

    public override void Initialize()
    {
        SubscribeLocalEvent<NanoChemComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<NanoChemComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<NanoChemComponent, BoundUserInterfaceMessageAttempt>(OnUiAttempt);
        SubscribeLocalEvent<NanoChemComponent, NanoChemSaveWorkspaceMessage>(OnSaveWorkspace);
        SubscribeLocalEvent<NanoChemComponent, NanoChemSaveSettingsMessage>(OnSaveSettings);
    }

    private void OnEmagged(Entity<NanoChemComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction)
            || _emag.CheckFlag(ent.Owner, EmagType.Interaction))
            return;

        args.Handled = true;
        if (_net.IsServer)
            PublishCatalog(ent, unlocked: true);
    }

    private void OnUiAttempt(Entity<NanoChemComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (!Equals(args.UiKey, NanoChemUiKey.Key) || args.Message is not OpenBoundInterfaceMessage)
            return;

        foreach (var actor in _ui.GetActors(ent.Owner, NanoChemUiKey.Key))
        {
            if (actor == args.Actor)
                continue;
            args.Cancel();
            return;
        }
    }

    private void OnOpened(Entity<NanoChemComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (_net.IsServer && Equals(args.UiKey, NanoChemUiKey.Key))
            PublishCatalog(ent, _emag.CheckFlag(ent.Owner, EmagType.Interaction));
    }

    private bool CanEdit(EntityUid actor) => _access.FindAccessTags(actor).Contains(ChemistryAccess);

    private bool IsOperator(EntityUid terminal, EntityUid actor) =>
        _ui.IsUiOpen(terminal, NanoChemUiKey.Key, actor) &&
        _ui.GetActors(terminal, NanoChemUiKey.Key).Count() == 1;

    private void OnSaveSettings(Entity<NanoChemComponent> ent, ref NanoChemSaveSettingsMessage args)
    {
        if (!_net.IsServer || !Equals(args.UiKey, NanoChemUiKey.Key) || !IsOperator(ent.Owner, args.Actor))
            return;

        if (CanEdit(args.Actor) && args.Settings.IsValid)
            ent.Comp.Settings = args.Settings;
        PublishCatalog(ent, _emag.CheckFlag(ent.Owner, EmagType.Interaction));
    }

    private void OnSaveWorkspace(Entity<NanoChemComponent> ent, ref NanoChemSaveWorkspaceMessage args)
    {
        if (!_net.IsServer || !Equals(args.UiKey, NanoChemUiKey.Key) || !IsOperator(ent.Owner, args.Actor) ||
            !_ui.TryGetUiState<NanoChemUiState>(ent.Owner, NanoChemUiKey.Key, out var state) ||
            args.Workspace is not { } work || !Enum.IsDefined(work.Tab) ||
            work.Orders == null || work.Orders.Length > NanoChemWorkspace.MaximumOrders ||
            work.Routes == null || work.Routes.Length > NanoChemWorkspace.MaximumRoutes ||
            work.Favorites == null || work.Favorites.Length > NanoChemWorkspace.MaximumFavorites ||
            work.CatalogQuery == null || work.CatalogQuery.Length > NanoChemWorkspace.MaximumText ||
            work.Stage?.Length > NanoChemWorkspace.MaximumText || work.Group?.Length > NanoChemWorkspace.MaximumText ||
            work.CatalogOffset is < 0 or > 4096 || work.Vessel is < 0 or > NanoChemWorkspace.VesselCount)
            return;

        bool Known(string? id) => id is { Length: > 0 and <= NanoChemWorkspace.MaximumText } &&
                                   Array.Exists(state.AllowedReagents, entry => entry.Id == id);
        bool Makes(string reagent, string? id) => id is { Length: > 0 and <= NanoChemWorkspace.MaximumText } &&
            Array.Exists(state.AllowedReactions, entry => entry.Id == id) &&
            _prototypes.TryIndex<ReactionPrototype>(id, out var reaction) &&
            reaction.Products.ContainsKey(new ProtoId<ReagentPrototype>(reagent));

        var orderIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var order in work.Orders)
            if (order.Hundredths is < 1 or > NanoChemWorkspace.MaximumHundredths || !Known(order.Reagent) ||
                !orderIds.Add(order.Reagent))
                return;

        ent.Comp.Workspace = work with
        {
            CatalogReagent = Known(work.CatalogReagent) ? work.CatalogReagent : null,
            SynthesisReagent = Known(work.SynthesisReagent) ? work.SynthesisReagent : null,
            Routes = work.Routes.Where(route => Known(route.Reagent) && Makes(route.Reagent, route.Reaction))
                .DistinctBy(route => route.Reagent).ToArray(),
            Favorites = work.Favorites.Where(Known).Distinct(StringComparer.Ordinal).ToArray(),
        };
    }

    private void PublishCatalog(Entity<NanoChemComponent> ent, bool unlocked)
    {
        var canEdit = _ui.GetActors(ent.Owner, NanoChemUiKey.Key).Any(CanEdit);
        if (_ui.TryGetUiState<NanoChemUiState>(ent.Owner, NanoChemUiKey.Key, out var old) &&
            old.Catalog == ent.Comp.Catalog && old.ShowRestricted == unlocked)
        {
            _ui.SetUiState(ent.Owner, NanoChemUiKey.Key, new NanoChemUiState(old.Catalog, unlocked,
                old.AllowedReagents, old.AllowedReactions, ent.Comp.Workspace, ent.Comp.Settings, canEdit));
            return;
        }
        if (!_prototypes.TryIndex(ent.Comp.Catalog, out var catalog))
        {
            _ui.SetUiState(ent.Owner, NanoChemUiKey.Key, new NanoChemUiState(ent.Comp.Catalog, unlocked, [], [], ent.Comp.Workspace, ent.Comp.Settings, canEdit));
            return;
        }

        var allowedReactions = catalog.GetRecipes(_prototypes, unlocked)
            .OrderBy(reaction => reaction.ID, StringComparer.Ordinal)
            .Select(reaction => new ProtoId<ReactionPrototype>(reaction.ID))
            .ToArray();
        var allowedReagents = catalog.GetReagents(_prototypes, unlocked)
            .OrderBy(reagent => reagent.ID, StringComparer.Ordinal)
            .Select(reagent => new ProtoId<ReagentPrototype>(reagent.ID))
            .ToArray();

        _ui.SetUiState(ent.Owner, NanoChemUiKey.Key,
            new NanoChemUiState(ent.Comp.Catalog, unlocked, allowedReagents, allowedReactions, ent.Comp.Workspace, ent.Comp.Settings, canEdit));
    }
}
