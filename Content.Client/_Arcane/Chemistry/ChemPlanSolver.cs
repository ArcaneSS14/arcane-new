using System.Linq;

namespace Content.Client._Arcane.Chemistry;

/// <summary>
/// Expands in-game reaction ratios into independent orders and a consolidated shopping list.
/// </summary>
internal sealed class ChemPlanSolver
{
    internal const int MaximumOrders = 16;
    internal const int MaximumVolume = 10000;
    private const int MaximumDepth = 20;
    private const int MaximumSteps = 256;
    private const int MaximumIngredient = 1000000000;
    private readonly Dictionary<string, Recipe[]> _recipes;
    private readonly IReadOnlySet<string> _stockReagents;

    public ChemPlanSolver(IEnumerable<Recipe> recipes, IReadOnlySet<string> stockReagents)
    {
        _stockReagents = stockReagents;
        _recipes = recipes.Where(recipe => recipe.Inputs.Length > 0)
            .SelectMany(recipe => recipe.Products.Where(product => product.Quantity > 0)
                .Select(product => (product.Id, Recipe: recipe)))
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

    public Plan Calculate(IReadOnlyList<Amount> orders)
    {
        var stock = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var catalysts = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var ordersWithSteps = new List<Order>(orders.Count);
        var incomplete = new HashSet<string>(StringComparer.Ordinal);
        var remainingSteps = MaximumSteps;

        foreach (var target in orders)
        {
            if (target.Quantity <= 0 || target.Quantity > MaximumVolume || ordersWithSteps.Count >= MaximumOrders)
                continue;

            var path = new HashSet<string>(StringComparer.Ordinal);
            var steps = new List<Step>();
            Expand(target.Id, target.Quantity, path, steps, target: true);
            ordersWithSteps.Add(new Order(target, steps));
        }

        return new Plan(stock, catalysts, ordersWithSteps, incomplete);

        void Expand(string id, decimal amount, HashSet<string> path, List<Step> steps, bool target = false)
        {
            if (!target && _stockReagents.Contains(id))
            {
                AddStock(id, amount);
                return;
            }

            _recipes.TryGetValue(id, out var alternatives);
            var recipe = path.Count < MaximumDepth && remainingSteps > 0 && !path.Contains(id)
                ? alternatives?.FirstOrDefault(candidate => candidate.Inputs.All(input =>
                    input.Id != id && !path.Contains(input.Id)))
                : null;
            if (recipe == null)
            {
                if (alternatives != null)
                    incomplete.Add(id);
                AddStock(id, amount);
                return;
            }

            var output = recipe.Products.First(product => product.Id == id).Quantity;
            var runs = recipe.Quantized ? decimal.Ceiling(amount / output) : amount / output;
            if (recipe.Inputs.Any(input => !input.Catalyst
                && (runs > MaximumIngredient || input.Amount * runs > MaximumIngredient)))
            {
                incomplete.Add(id);
                AddStock(id, amount);
                return;
            }

            remainingSteps--;
            path.Add(id);
            var required = new Ingredient[recipe.Inputs.Length];
            for (var index = 0; index < recipe.Inputs.Length; index++)
            {
                var input = recipe.Inputs[index];
                var quantity = input.Catalyst ? input.Amount : input.Amount * runs;
                required[index] = input with { Amount = quantity };

                if (!input.Catalyst)
                {
                    Expand(input.Id, quantity, path, steps);
                    continue;
                }

                // Retain a shared catalyst reserve; only synthesize or source its shortfall.
                var held = catalysts.GetValueOrDefault(input.Id);
                if (held < quantity)
                {
                    catalysts[input.Id] = quantity;
                    Expand(input.Id, quantity - held, path, steps);
                }
            }

            path.Remove(id);
            var products = recipe.Products.Select(product => product with { Quantity = product.Quantity * runs }).ToArray();
            steps.Add(new Step(recipe, new Amount(id, output * runs), required, products));
        }

        void AddStock(string id, decimal amount)
        {
            stock[id] = stock.GetValueOrDefault(id) + amount;
        }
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
