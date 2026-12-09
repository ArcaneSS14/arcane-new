using System.Linq;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Trauma.Common.Reagents;
using Robust.Shared.Prototypes;

namespace Content.Shared._Arcane.Chemistry;

/// <summary>
/// Describes the products listed by a planner and which recipe paths require an unlocked catalog.
/// </summary>
[Prototype]
public sealed partial class ChemCalculatorCatalogPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public HashSet<ProtoId<ReagentGroupPrototype>> ExcludedProductGroups = [];

    [DataField]
    public HashSet<ProtoId<ReagentGroupPrototype>> RestrictedGroups = [];

    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> RestrictedReagents = [];

    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> RestrictedExceptions = [];

    [DataField]
    public bool RestrictContraband = true;

    public IEnumerable<ReactionPrototype> GetRecipes(IPrototypeManager prototypes, bool showRestricted)
    {
        var excludedProducts = new HashSet<ProtoId<ReagentPrototype>>();
        var restricted = new HashSet<ProtoId<ReagentPrototype>>();
        foreach (var reagent in prototypes.EnumeratePrototypes<ReagentPrototype>())
        {
            if (ExcludedProductGroups.Contains(reagent.Group))
                excludedProducts.Add(reagent.ID);

            if (!showRestricted && (RestrictedGroups.Contains(reagent.Group)
                || (RestrictContraband && reagent.ContrabandSeverity != null)))
                restricted.Add(reagent.ID);
        }

        if (!showRestricted)
        {
            restricted.UnionWith(RestrictedReagents);
            restricted.ExceptWith(RestrictedExceptions);
        }

        foreach (var reaction in prototypes.EnumeratePrototypes<ReactionPrototype>())
        {
            if (reaction.Products.Count == 0 || reaction.Reactants.Count == 0
                || reaction.Products.Keys.Any(excludedProducts.Contains)
                || reaction.Products.Keys.Any(restricted.Contains)
                || reaction.Reactants.Keys.Any(restricted.Contains))
                continue;

            yield return reaction;
        }
    }
}
