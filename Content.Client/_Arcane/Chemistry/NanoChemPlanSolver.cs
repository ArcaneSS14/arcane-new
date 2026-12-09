using System.Linq;

namespace Content.Client._Arcane.Chemistry;

/// <summary>
/// Plans batches in executable order, carrying only available reagent surplus and a separate catalyst reserve.
/// </summary>
internal sealed class NanoChemPlanSolver
{
    internal const int MaximumOrders = 16;
    internal const int MaximumVolume = 10000;
    private const int MaximumDepth = 20;
    private const int MaximumSteps = 256;
    private const int MaximumSearchWork = 4096;
    private const int MaximumIngredients = 64;
    private static readonly decimal MaximumIngredient = 1000000m;
    private static readonly decimal Hundredth = 0.01m;
    // The reaction engine multiplies two signed int-backed FixedPoint2 values before scaling.
    private static readonly decimal MaximumReactionProduct = int.MaxValue / 10000m;
    private readonly Dictionary<string, Recipe[]> _recipes;
    private readonly IReadOnlySet<string> _stockReagents;

    public NanoChemPlanSolver(IEnumerable<Recipe> recipes, IReadOnlySet<string> stockReagents)
    {
        _stockReagents = stockReagents;
        _recipes = recipes.Where(IsValidRecipe)
            .SelectMany(recipe => recipe.Products.Select(product => (product.Id, Recipe: recipe)))
            .GroupBy(entry => entry.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Recipe)
                .OrderBy(recipe => !string.Equals(recipe.Id, group.Key, StringComparison.Ordinal))
                .ThenBy(recipe => recipe.Source)
                .ThenBy(recipe => recipe.Products.Length > 1)
                .ThenBy(recipe => recipe.Mixers.Length != 0)
                .ThenBy(recipe => recipe.Id, StringComparer.Ordinal)
                .ToArray(), StringComparer.Ordinal);
    }

    public IEnumerable<string> Products => _recipes.Keys;

    public Plan Calculate(IReadOnlyList<Amount> orders, IReadOnlyDictionary<string, string>? preferred = null)
    {
        var state = new PlanningState();
        var ranges = new List<OrderRange>(Math.Min(orders.Count, MaximumOrders));
        var incomplete = new HashSet<string>(StringComparer.Ordinal);
        var path = new HashSet<string>(StringComparer.Ordinal);
        var steps = new List<PendingStep>();
        var work = MaximumSearchWork;

        foreach (var target in orders.Take(MaximumOrders))
        {
            if (string.IsNullOrEmpty(target.Id) || !IsRepresentable(target.Quantity) || target.Quantity > MaximumVolume)
                continue;

            var start = steps.Count;
            string? preferredRecipe = null;
            preferred?.TryGetValue(target.Id, out preferredRecipe);
            var original = state.Clone();
            if (!TrySupply(target.Id, target.Quantity, true, preferredRecipe, out _))
            {
                // A failed route does not keep speculative materials or partial reaction steps.
                state = original;
                RemoveSteps(start);
                if (_recipes.ContainsKey(target.Id))
                    incomplete.Add(target.Id);
                AddStock(target.Id, target.Quantity);
            }

            ranges.Add(new OrderRange(target, start, steps.Count));
        }

        return new Plan(state.Stock, state.Catalysts.ToDictionary(pair => pair.Key, pair => pair.Value.Quantity),
            ConsolidateSteps(steps, ranges), incomplete);

        bool TrySupply(string id, decimal amount, bool target, string? preferredRecipe, out int dependency)
        {
            dependency = -1;
            if (work-- <= 0 || !IsRepresentable(amount))
                return false;

            // Deliveries from a finished batch are removed from available inventory; only real excess is credited.
            if (state.Surplus.TryGetValue(id, out var spare))
            {
                var used = Math.Min(amount, spare.Quantity);
                if (used > 0)
                    dependency = spare.LastProducer;
                amount -= used;
                state.Surplus[id] = spare with { Quantity = spare.Quantity - used };
                if (amount == 0)
                    return true;
            }

            if ((!target && _stockReagents.Contains(id)) || !_recipes.TryGetValue(id, out var alternatives))
                return AddStock(id, amount);

            if (path.Count >= MaximumDepth || steps.Count >= MaximumSteps || !path.Add(id))
                return false;

            try
            {
                var preferredIndex = preferredRecipe is not null
                    ? Array.FindIndex(alternatives, recipe => recipe.Id == preferredRecipe)
                    : -1;
                // Try an authorized preferred root route first; otherwise retain the stable catalog ranking.
                for (var attempt = preferredIndex < 0 ? 0 : -1; attempt < alternatives.Length && work-- > 0; attempt++)
                {
                    if (attempt >= 0 && attempt == preferredIndex)
                        continue;

                    var recipe = alternatives[attempt < 0 ? preferredIndex : attempt];
                    if (!TryGetBatch(recipe, id, amount, out var inputs, out var products, out var output))
                        continue;

                    var checkpoint = state.Clone();
                    var stepStart = steps.Count;
                    var prerequisite = -1;
                    var valid = true;

                    // Make intermediates before drawing stock and reserving catalysts. Their byproducts
                    // may cover another input, but only after its producing step has actually been planned.
                    foreach (var input in inputs.OrderBy(item => item.Catalyst)
                                 .ThenBy(item => _stockReagents.Contains(item.Id))
                                 .ThenByDescending(item => CanCoverSibling(item.Id, inputs)))
                    {
                        if (input.Catalyst)
                        {
                            var reserve = state.Catalysts.GetValueOrDefault(input.Id, new Inventory(0, -1));
                            var shortfall = input.Amount - reserve.Quantity;
                            if (shortfall > 0)
                            {
                                if (!TrySupply(input.Id, shortfall, false, null, out var origin))
                                {
                                    valid = false;
                                    break;
                                }

                                reserve = new Inventory(input.Amount, Math.Max(reserve.LastProducer, origin));
                                state.Catalysts[input.Id] = reserve;
                            }

                            prerequisite = Math.Max(prerequisite, reserve.LastProducer);
                        }
                        else if (TrySupply(input.Id, input.Amount, false, null, out var origin))
                        {
                            prerequisite = Math.Max(prerequisite, origin);
                        }
                        else
                        {
                            valid = false;
                            break;
                        }
                    }

                    if (valid && steps.Count < MaximumSteps)
                    {
                        var index = steps.Count;
                        foreach (var product in products)
                        {
                            var remaining = product.Quantity - (product.Id == id ? amount : 0);
                            if (remaining <= 0)
                                continue;

                            var previous = state.Surplus.GetValueOrDefault(product.Id);
                            if (previous.Quantity + remaining > MaximumIngredient)
                            {
                                valid = false;
                                break;
                            }

                            state.Surplus[product.Id] = new Inventory(previous.Quantity + remaining, index);
                        }

                        if (valid)
                        {
                            steps.Add(new PendingStep(new Step(recipe, new Amount(id, output), inputs, products),
                                prerequisite, target));
                            dependency = index;
                            return true;
                        }
                    }

                    state = checkpoint;
                    RemoveSteps(stepStart);
                }

                return false;
            }
            finally
            {
                path.Remove(id);
            }
        }

        bool AddStock(string id, decimal amount)
        {
            var total = state.Stock.GetValueOrDefault(id) + amount;
            if (total > MaximumIngredient)
                return false;

            state.Stock[id] = total;
            return true;
        }

        void RemoveSteps(int start) => steps.RemoveRange(start, steps.Count - start);
    }

    private bool CanCoverSibling(string id, Ingredient[] inputs)
    {
        if (!_recipes.TryGetValue(id, out var alternatives))
            return false;

        // Only a ranking heuristic. Availability is verified against the inventory, never inferred from this.
        return alternatives.Take(8).Any(recipe =>
            recipe.Products.Any(product => product.Id != id && inputs.Any(input => input.Id == product.Id)));
    }

    private static bool IsValidRecipe(Recipe recipe) =>
        recipe.Inputs.Length is > 0 and <= MaximumIngredients
        && recipe.Products.Length is > 0 and <= MaximumIngredients
        && recipe.Inputs.Any(input => !input.Catalyst)
        && recipe.Inputs.All(input => !string.IsNullOrEmpty(input.Id) && IsRepresentable(input.Amount))
        && recipe.Products.All(product => !string.IsNullOrEmpty(product.Id) && IsRepresentable(product.Quantity));

    private static bool IsRepresentable(decimal amount) =>
        amount >= Hundredth && amount <= MaximumIngredient && decimal.Round(amount, 2) == amount;

    private static bool TryGetBatch(Recipe recipe, string id, decimal amount,
        out Ingredient[] inputs, out Amount[] products, out decimal output)
    {
        inputs = [];
        products = [];
        output = 0;
        var unitOutput = recipe.Products.First(product => product.Id == id).Quantity;
        var runs = recipe.Quantized ? decimal.Ceiling(amount / unitOutput) : RoundUp(amount / unitOutput);
        if (runs <= 0 || runs > MaximumIngredient)
            return false;

        inputs = new Ingredient[recipe.Inputs.Length];
        var actualRuns = decimal.MaxValue;
        for (var i = 0; i < inputs.Length; i++)
        {
            var input = recipe.Inputs[i];
            if (input.Catalyst)
            {
                // Unquantized reactions test presence only. Quantized ones test their reagent threshold.
                inputs[i] = input with { Amount = recipe.Quantized ? input.Amount : Hundredth };
                continue;
            }

            var dose = RoundUp(input.Amount * runs);
            if (!IsRepresentable(dose))
                return false;

            inputs[i] = input with { Amount = dose };
            actualRuns = Math.Min(actualRuns, RoundDown(dose / input.Amount));
        }

        if (recipe.Quantized)
            actualRuns = decimal.Floor(actualRuns);

        if (actualRuns <= 0 || actualRuns > MaximumIngredient
            || recipe.Inputs.Any(input => !input.Catalyst && input.Amount * actualRuns > MaximumReactionProduct))
            return false;

        products = new Amount[recipe.Products.Length];
        for (var i = 0; i < products.Length; i++)
        {
            var product = recipe.Products[i];
            if (product.Quantity * actualRuns > MaximumReactionProduct)
                return false;

            var quantity = RoundDown(product.Quantity * actualRuns);
            products[i] = product with { Quantity = quantity };
            if (product.Id == id)
                output = quantity;
        }

        return output >= amount;
    }

    private static decimal RoundUp(decimal value) => decimal.Ceiling(value * 100) / 100;
    private static decimal RoundDown(decimal value) => decimal.Floor(value * 100) / 100;

    private static IReadOnlyList<Order> ConsolidateSteps(List<PendingStep> steps, List<OrderRange> ranges)
    {
        var orders = new List<Order>(ranges.Count);
        var mergeTargets = new Dictionary<(string Recipe, string Product), (int Index, List<Step> Steps, int Position)>();
        foreach (var range in ranges)
        {
            var result = new List<Step>(range.End - range.Start);
            for (var index = range.Start; index < range.End; index++)
            {
                var current = steps[index];
                var key = (current.Step.Recipe.Id, current.Step.Output.Id);
                if (!current.IsTarget && mergeTargets.TryGetValue(key, out var target) && current.Prerequisite < target.Index
                    && TryMerge(target.Steps[target.Position], current.Step, out var merged))
                {
                    target.Steps[target.Position] = merged;
                    continue;
                }

                if (!current.IsTarget)
                    mergeTargets[key] = (index, result, result.Count);
                result.Add(current.Step);
            }

            orders.Add(new Order(range.Target, result));
        }

        return orders;
    }

    private static bool TryMerge(Step first, Step second, out Step result)
    {
        result = first;
        var desired = first.Output.Quantity + second.Output.Quantity;
        if (!TryGetBatch(first.Recipe, first.Output.Id, desired, out var inputs, out var products, out var output)
            || output != desired)
            return false;

        // A combined dose must not change the actual engine ratios, catalysts or byproduct amounts.
        // Otherwise the later reactions may no longer correspond to the credited inventory.
        for (var i = 0; i < inputs.Length; i++)
        {
            var expected = inputs[i].Catalyst
                ? Math.Max(first.Inputs[i].Amount, second.Inputs[i].Amount)
                : first.Inputs[i].Amount + second.Inputs[i].Amount;
            if (inputs[i].Amount != expected)
                return false;
        }

        for (var i = 0; i < products.Length; i++)
        {
            if (products[i].Quantity != first.Products[i].Quantity + second.Products[i].Quantity)
                return false;
        }

        result = new Step(first.Recipe, first.Output with { Quantity = output }, inputs, products);
        return true;
    }

    private readonly record struct Inventory(decimal Quantity, int LastProducer);
    private sealed record PendingStep(Step Step, int Prerequisite, bool IsTarget);
    private readonly record struct OrderRange(Amount Target, int Start, int End);

    private sealed class PlanningState
    {
        public Dictionary<string, decimal> Stock { get; private init; } = new(StringComparer.Ordinal);
        public Dictionary<string, Inventory> Surplus { get; private init; } = new(StringComparer.Ordinal);
        public Dictionary<string, Inventory> Catalysts { get; private init; } = new(StringComparer.Ordinal);

        public PlanningState Clone() => new()
        {
            Stock = new Dictionary<string, decimal>(Stock, StringComparer.Ordinal),
            Surplus = new Dictionary<string, Inventory>(Surplus, StringComparer.Ordinal),
            Catalysts = new Dictionary<string, Inventory>(Catalysts, StringComparer.Ordinal),
        };
    }

    internal sealed record Recipe(string Id, Ingredient[] Inputs, Amount[] Products, float MinTemperature,
        float MaxTemperature, string[] Mixers, bool Quantized, bool Source);
    internal readonly record struct Amount(string Id, decimal Quantity);
    internal readonly record struct Ingredient(string Id, decimal Amount, bool Catalyst);
    internal sealed record Step(Recipe Recipe, Amount Output, Ingredient[] Inputs, Amount[] Products);
    internal sealed record Order(Amount Target, IReadOnlyList<Step> Steps);
    internal sealed record Plan(IReadOnlyDictionary<string, decimal> Stock, IReadOnlyDictionary<string, decimal> Catalysts,
        IReadOnlyList<Order> Orders, IReadOnlySet<string> Incomplete);
}
