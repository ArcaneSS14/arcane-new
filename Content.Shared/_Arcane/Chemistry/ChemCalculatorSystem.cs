using System.Linq;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Emag.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Arcane.Chemistry;

/// <summary>
/// Unlocks the contraband index on an individual planner when a cryptographic sequencer is used.
/// </summary>
public sealed partial class ChemCalculatorSystem : EntitySystem
{
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<ChemCalculatorComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<ChemCalculatorComponent, BoundUIOpenedEvent>(OnOpened);
    }

    private void OnEmagged(Entity<ChemCalculatorComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction)
            || _emag.CheckFlag(ent.Owner, EmagType.Interaction))
            return;

        args.Handled = true;
        if (_net.IsServer)
            PublishCatalog(ent, unlocked: true);
    }

    private void OnOpened(Entity<ChemCalculatorComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (_net.IsServer && Equals(args.UiKey, ChemCalculatorUiKey.Key))
        {
            var unlocked = _emag.CheckFlag(ent.Owner, EmagType.Interaction);
            if (!_ui.TryGetUiState<ChemCalculatorUiState>(ent.Owner, ChemCalculatorUiKey.Key, out var state)
                || state.Catalog != ent.Comp.Catalog || state.ShowRestricted != unlocked)
                PublishCatalog(ent, unlocked);
        }
    }

    private void PublishCatalog(Entity<ChemCalculatorComponent> ent, bool unlocked)
    {
        if (!_prototypes.TryIndex(ent.Comp.Catalog, out var catalog))
        {
            _ui.SetUiState(ent.Owner, ChemCalculatorUiKey.Key, new ChemCalculatorUiState(ent.Comp.Catalog, unlocked, [], []));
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

        _ui.SetUiState(ent.Owner, ChemCalculatorUiKey.Key,
            new ChemCalculatorUiState(ent.Comp.Catalog, unlocked, allowedReagents, allowedReactions));
    }
}
