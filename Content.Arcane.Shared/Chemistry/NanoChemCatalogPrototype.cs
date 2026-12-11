using System.Linq;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Trauma.Common.Reagents;

namespace Content.Arcane.Shared.Chemistry;

/// <summary>
/// Describes the products listed by a planner and which recipe paths require an unlocked catalog.
/// </summary>
[Prototype]
public sealed partial class NanoChemCatalogPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Groups hidden as catalog entries in both modes. Their reagents can still be inputs or incidental products of an allowed reaction.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<ReagentGroupPrototype>> ExcludedProductGroups = [];

    /// <summary>
    /// Groups hidden in licensed mode unless the reagent is listed in RestrictedExceptions.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<ReagentGroupPrototype>> RestrictedGroups = [];

    /// <summary>
    /// Individual reagent IDs hidden in licensed mode, including any reaction that consumes or produces them.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> RestrictedReagents = [];

    /// <summary>
    /// Reagents allowed in licensed mode despite a group, individual or contraband restriction. Product-group exclusions still apply.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> RestrictedExceptions = [];

    /// <summary>
    /// Treat any reagent with a configured contraband severity, department or job restriction as restricted in licensed mode.
    /// </summary>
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

    /// <summary>Checks whether a reagent must be hidden in this catalog mode, even as an ingredient.</summary>
    public bool IsRestricted(ReagentPrototype reagent, bool showRestricted)
    {
        return !showRestricted && !RestrictedExceptions.Contains(reagent.ID)
            && (RestrictedReagents.Contains(reagent.ID) || RestrictedGroups.Contains(reagent.Group)
                || (RestrictContraband && (reagent.ContrabandSeverity != null ||
                    reagent.AllowedDepartments.Count > 0 || reagent.AllowedJobs.Count > 0)));
    }
}
