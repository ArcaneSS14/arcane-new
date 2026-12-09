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

    public IEnumerable<ReagentPrototype> GetReagents(IPrototypeManager prototypes, bool showRestricted)
    {
        foreach (var reagent in prototypes.EnumeratePrototypes<ReagentPrototype>())
        {
            if (!ExcludedProductGroups.Contains(reagent.Group) && !IsRestricted(reagent, showRestricted))
                yield return reagent;
        }
    }

    public IEnumerable<ReactionPrototype> GetRecipes(IPrototypeManager prototypes, bool showRestricted)
    {
        var usable = new HashSet<ProtoId<ReagentPrototype>>();
        var products = new HashSet<ProtoId<ReagentPrototype>>();
        foreach (var reagent in prototypes.EnumeratePrototypes<ReagentPrototype>())
        {
            if (IsRestricted(reagent, showRestricted))
                continue;

            usable.Add(reagent.ID);
            if (!ExcludedProductGroups.Contains(reagent.Group))
                products.Add(reagent.ID);
        }

        foreach (var reaction in prototypes.EnumeratePrototypes<ReactionPrototype>())
        {
            if (!reaction.Reactants.Values.Any(reactant => reactant.Amount > 0) ||
                !reaction.Products.Any(product => product.Value > 0 && products.Contains(product.Key)) ||
                reaction.Products.Keys.Any(product => !usable.Contains(product)) ||
                reaction.Reactants.Keys.Any(reactant => !usable.Contains(reactant)))
                continue;

            // An excluded catalog product can still appear in a legitimate route as a reactant or co-product.
            yield return reaction;
        }
    }

    private bool IsRestricted(ReagentPrototype reagent, bool showRestricted)
    {
        return !showRestricted && !RestrictedExceptions.Contains(reagent.ID)
            && (RestrictedReagents.Contains(reagent.ID) || RestrictedGroups.Contains(reagent.Group)
                || (RestrictContraband && reagent.ContrabandSeverity != null));
    }
}
