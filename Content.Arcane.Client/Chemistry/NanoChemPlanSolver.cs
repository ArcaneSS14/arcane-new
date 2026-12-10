using System.Linq;
using Content.Arcane.Shared.Chemistry;

namespace Content.Arcane.Client.Chemistry;

/// <summary>
/// Plans reaction dependencies and equipment-constrained batches without simulating live chemistry.
/// </summary>
internal sealed class NanoChemPlanSolver
{
    internal const int MaximumOrders = 16;
    internal const int MaximumVolume = 10000;
    private const int MaximumDepth = 20;
    private const int MaximumSteps = 256;
    private const int MaximumSearchWork = 4096;
    private const int MaximumBatchCostEvaluations = 16384;
    private const int MaximumBatchCostEvaluationsPerRoute = 512;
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
                .ThenByDescending(recipe => recipe.Priority)
                .ThenBy(recipe => recipe.Products.Length > 1)
                .ThenBy(recipe => recipe.Mixers.Length != 0)
                .ThenBy(recipe => recipe.Id, StringComparer.Ordinal)
                .ToArray(), StringComparer.Ordinal);
    }

    public IEnumerable<string> Products => _recipes.Keys;

    public Plan Calculate(IReadOnlyList<Amount> orders, IReadOnlyDictionary<string, string>? preferred = null, Equipment equipment = default)
    {
        var state = new PlanningState();
        var ranges = new List<OrderRange>(Math.Min(orders.Count, MaximumOrders));
        var incomplete = new HashSet<string>(StringComparer.Ordinal);
        var path = new HashSet<string>(StringComparer.Ordinal);
        var steps = new List<PendingStep>();
        var work = MaximumSearchWork;
        var batchCostBudget = MaximumBatchCostEvaluations;
        var keepExactTarget = false;

        foreach (var target in orders.Take(MaximumOrders))
        {
            if (string.IsNullOrEmpty(target.Id) || !IsRepresentable(target.Quantity) || target.Quantity > MaximumVolume)
            {
                if (!string.IsNullOrEmpty(target.Id))
                {
                    incomplete.Add(target.Id);
                    ranges.Add(new OrderRange(target, steps.Count, steps.Count, equipment.Enabled ? 0 : null, []));
                }

                continue;
            }

            var start = steps.Count;
            var original = state.Clone();
            var bounds = equipment.Enabled && (equipment.Settings.HasValue || equipment.Dispenser)
                ? new YieldRange(
                    equipment.Policy.AtLeastRequested ? target.Quantity
                        : Math.Max(0, target.Quantity - equipment.Policy.Allowance(target.Quantity, equipment.Policy.Shortfall)),
                    target.Quantity + equipment.Policy.Allowance(target.Quantity, equipment.Policy.Surplus))
                : (YieldRange?) null;
            // Establish the exact (or nearest representable) route first. If the search budget
            // runs out in the second pass, keep this known route rather than accepting unproven savings.
            var compareRoutes = equipment.UsesMachines && bounds is { } range &&
                                (range.Low < target.Quantity || range.High > target.Quantity);
            keepExactTarget = compareRoutes;
            var found = TrySupply(target.Id, target.Quantity, true, bounds, out var sources, out var delivered);
            keepExactTarget = false;
            // A delivery with no reaction steps cannot be made cheaper by planning more batches.
            if (compareRoutes && work > 0 && (!found || steps.Count != start))
            {
                var baselineState = state;
                var baselineSteps = steps.Skip(start).ToArray();
                var baselineSources = sources;
                var baselineYield = delivered;
                state = original.Clone();
                RemoveSteps(start);
                var alternative = TrySupply(target.Id, target.Quantity, true, bounds, out sources, out delivered);

                if (alternative && (!found || delivered != baselineYield &&
                    baselineSteps.Sum(step => StepActions(step.Step, equipment)) -
                    steps.Skip(start).Sum(step => StepActions(step.Step, equipment)) >= equipment.Policy.MinimumSavings))
                {
                    found = true;
                }
                else
                {
                    state = baselineState;
                    RemoveSteps(start);
                    steps.AddRange(baselineSteps);
                    sources = baselineSources;
                    delivered = baselineYield;
                }
            }

            if (!found)
            {
                // A failed route does not keep speculative materials or partial reaction steps.
                state = original;
                RemoveSteps(start);
                incomplete.Add(target.Id);
                sources = [];
                delivered = 0;
                if (!equipment.Enabled && AddStock(target.Id, target.Quantity))
                    sources = [new SupplySource(null, target.Quantity)];
            }

            ranges.Add(new OrderRange(target, start, steps.Count, equipment.Enabled ? delivered : null, sources));
        }

        var catalysts = equipment.Enabled
            ? steps.SelectMany(step => step.Step.Inputs).Where(input => input.Catalyst)
                .GroupBy(input => input.Id, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Sum(input => input.Amount), StringComparer.Ordinal)
            : state.Catalysts.ToDictionary(pair => pair.Key, pair => pair.Value.Sum(source => source.Quantity));
        return new Plan(state.Stock, catalysts, ConsolidateSteps(steps, ranges, !equipment.Enabled), incomplete);

        bool TrySupply(string id, decimal amount, bool target, YieldRange? bounds,
            out SupplySource[] sources, out decimal delivered)
        {
            sources = [];
            delivered = 0;
            if (work-- <= 0 || !IsRepresentable(amount))
                return false;

            // Compute tolerance on the full order, then subtract actual withdrawals from both bounds.
            var stock = new List<SupplySource>();
            if (state.Surplus.TryGetValue(id, out var spare))
            {
                var cursor = new SupplyCursor(spare);
                cursor.Take(amount, stock);
                delivered = stock.Sum(source => source.Quantity);
                amount -= delivered;
                state.Surplus[id] = cursor.TakeRemaining();
                if (amount == 0 || target && !keepExactTarget && delivered > 0 &&
                    bounds is { } allowed && delivered >= allowed.Low)
                {
                    sources = stock.ToArray();
                    return true;
                }
            }

            var fromDispenserStock = !target && _stockReagents.Contains(id);
            if (!_recipes.TryGetValue(id, out var alternatives))
                return TryExternalStock(id, amount, stock, out sources, ref delivered);

            var preferredIndex = preferred != null && preferred.TryGetValue(id, out var preferredRecipe)
                ? Array.FindIndex(alternatives, recipe => recipe.Id == preferredRecipe)
                : -1;
            if (fromDispenserStock && preferredIndex < 0)
                return TryExternalStock(id, amount, stock, out sources, ref delivered);

            if (path.Count >= MaximumDepth || steps.Count >= MaximumSteps || !path.Add(id))
                return fromDispenserStock && TryExternalStock(id, amount, stock, out sources, ref delivered);

            var residualBounds = bounds is { } range
                ? new YieldRange(Math.Max(0, range.Low - delivered), range.High - delivered)
                : (YieldRange?) null;
            try
            {
                // Try the preferred authorized route for this reagent before the stable catalog ranking.
                for (var attempt = preferredIndex < 0 ? 0 : -1; attempt < alternatives.Length && work-- > 0; attempt++)
                {
                    if (attempt >= 0 && attempt == preferredIndex)
                        continue;

                    var recipe = alternatives[attempt < 0 ? preferredIndex : attempt];
                    Batch[]? batches = null;
                    Ingredient[] inputs;
                    Amount[] products;
                    decimal output;
                    if (equipment.Enabled
                        ? !TryGetPracticalBatches(recipe, id, amount, equipment, target, residualBounds, keepExactTarget,
                            ref batchCostBudget, out inputs, out products, out output, out batches)
                        : !TryGetBatch(recipe, id, amount, out inputs, out products, out output))
                        continue;

                    var checkpoint = state.Clone();
                    var stepStart = steps.Count;
                    var prerequisite = -1;
                    var inputSources = new Dictionary<string, SupplySource[]>(StringComparer.Ordinal);
                    var valid = true;

                    // Make intermediates before drawing stock and reserving catalysts. Their byproducts
                    // may cover another input, but only after its producing step has actually been planned.
                    var orderedInputs = inputs.Length == 1
                        ? inputs.AsEnumerable()
                        : inputs.OrderBy(item => item.Catalyst)
                            .ThenBy(item => _stockReagents.Contains(item.Id))
                            .ThenByDescending(item => CanCoverSibling(item.Id, inputs));
                    foreach (var input in orderedInputs)
                    {
                        SupplySource[] suppliedInputs;
                        if (input.Catalyst && batches == null)
                        {
                            // Only the abstract calculation can assume catalyst recovery between reactions.
                            var reserve = state.Catalysts.GetValueOrDefault(input.Id) ?? [];
                            var shortfall = input.Amount - reserve.Sum(source => source.Quantity);
                            if (shortfall > 0)
                            {
                                if (!TrySupply(input.Id, shortfall, false, null, out var added, out _))
                                {
                                    valid = false;
                                    break;
                                }

                                reserve = [.. reserve, .. added];
                                state.Catalysts[input.Id] = reserve;
                            }

                            var required = new List<SupplySource>();
                            new SupplyCursor(reserve).Take(input.Amount, required);
                            suppliedInputs = required.ToArray();
                        }
                        else if (!TrySupply(input.Id, input.Amount, false, null, out suppliedInputs, out _))
                        {
                            valid = false;
                            break;
                        }

                        inputSources.Add(input.Id, suppliedInputs);
                        foreach (var source in suppliedInputs)
                            prerequisite = Math.Max(prerequisite, source.StepIndex ?? -1);
                    }

                    if (valid && steps.Count < MaximumSteps)
                    {
                        var supplied = target && equipment.Enabled ? output : amount;
                        var index = steps.Count;
                        foreach (var product in products)
                        {
                            var remaining = product.Quantity - (product.Id == id ? supplied : 0);
                            if (remaining <= 0 || equipment.DiscardsSurplus)
                                continue;

                            var previous = state.Surplus.GetValueOrDefault(product.Id) ?? [];
                            if (previous.Sum(source => source.Quantity) + remaining > MaximumIngredient)
                            {
                                valid = false;
                                break;
                            }

                            state.Surplus[product.Id] = [.. previous, new SupplySource(index, remaining)];
                        }

                        if (valid)
                        {
                            steps.Add(new PendingStep(new Step(recipe, new Amount(id, output), inputs, products,
                                batches == null ? null : AllocateBatches(batches, inputSources), supplied, inputSources, index),
                                prerequisite, target));
                            stock.Add(new SupplySource(index, supplied));
                            sources = stock.ToArray();
                            delivered += supplied;
                            return true;
                        }
                    }

                    state = checkpoint;
                    RemoveSteps(stepStart);
                }

                return fromDispenserStock && TryExternalStock(id, amount, stock, out sources, ref delivered);
            }
            finally
            {
                path.Remove(id);
            }
        }

        bool TryExternalStock(string id, decimal amount, List<SupplySource> stock, out SupplySource[] sources, ref decimal delivered)
        {
            sources = [];
            if (!AddStock(id, amount))
                return false;

            delivered += amount;
            stock.Add(new SupplySource(null, amount));
            sources = stock.ToArray();
            return true;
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

    private bool TryGetPracticalBatches(Recipe recipe, string id, decimal amount, Equipment equipment,
        bool target, YieldRange? bounds, bool keepExactTarget, ref int batchCostBudget,
        out Ingredient[] inputs, out Amount[] products, out decimal output, out Batch[] batches)
    {
        inputs = [];
        products = [];
        output = 0;
        batches = [];

        // A multiplier of (grid * 100 / divisor) scales every coefficient onto the same volume grid.
        // Include products in the GCD so their amounts are measurable too; never round each input separately.
        var divisor = 0L;
        foreach (var input in recipe.Inputs)
        {
            if (!input.Catalyst)
                divisor = Gcd(divisor, (long) (input.Amount * 100));
        }
        foreach (var product in recipe.Products)
            divisor = Gcd(divisor, (long) (product.Quantity * 100));
        var grid = equipment.WholeUnits ? 1m : Hundredth;
        // Engine reaction counts are hundredths, or integers for quantized recipes.
        divisor = Gcd(divisor, (long) (grid * (recipe.Quantized ? 100 : 10000)));
        if (divisor == 0)
            return false;

        var baseInputs = recipe.Inputs.Select(input => input with
        {
            Amount = !input.Catalyst ? (input.Amount * 100 / divisor) * grid
                : recipe.Quantized ? decimal.Ceiling(input.Amount / grid) * grid : grid,
        }).ToArray();
        var baseProducts = recipe.Products.Select(product => product with
        {
            Quantity = (product.Quantity * 100 / divisor) * grid,
        }).ToArray();
        var perUnit = baseProducts.First(product => product.Id == id).Quantity;
        var ideal = amount / perUnit;
        // Final deliveries may be the nearest positive practical batch, but prerequisites
        // must always cover the full amount needed by the next step.
        var required = target ? Math.Max(1, decimal.Round(ideal, 0, MidpointRounding.AwayFromZero))
            : decimal.Ceiling(ideal);
        var reserve = baseInputs.Where(input => input.Catalyst).Sum(input => input.Amount);
        var peakPerUnit = Math.Max(baseInputs.Where(input => !input.Catalyst).Sum(input => input.Amount),
            baseProducts.Sum(product => product.Quantity));
        var engineLimit = baseInputs.Where(input => !input.Catalyst).Max(input => input.Amount);
        engineLimit = Math.Max(engineLimit, baseProducts.Max(product => product.Quantity));
        var capacity = equipment.Capacity ?? MaximumIngredient;
        var perBatch = Math.Min(decimal.Floor((capacity - reserve) / peakPerUnit),
            decimal.Floor(MaximumReactionProduct / engineLimit));
        if (equipment.MaxPour is { } maxPour)
        {
            // A dose may need to be pre-measured and added in one pour when the vessel does not fit a machine.
            // Bound it here so the plan cannot rely on a transfer larger than the vessel permits.
            var largest = baseInputs.Where(input => !input.Catalyst).Max(input => input.Amount);
            perBatch = Math.Min(perBatch, decimal.Floor(maxPour / largest));
        }
        else if (equipment.TriggerMaxPour is { } triggerMaxPour && baseInputs.Length > 1)
        {
            // A compatible vessel can receive several button doses directly. Only the last
            // reacting ingredient may need staging; choose a size where at least one can fit.
            var smallest = baseInputs.Where(input => !input.Catalyst).Min(input => input.Amount);
            perBatch = Math.Min(perBatch, decimal.Floor(triggerMaxPour / smallest));
        }
        if (required <= 0 || perBatch < 1)
            return false;

        var maximumBatch = perBatch;
        var low = required;
        var high = required;
        if (bounds is { } allowed)
        {
            low = Math.Max(1, decimal.Ceiling(allowed.Low / perUnit));
            high = decimal.Floor(allowed.High / perUnit);
            if (low > high)
                return false;
            required = Math.Clamp(required, low, high);
        }
        else if (!target && equipment.UsesMachines)
        {
            // Only grow precursors: they must still cover every downstream withdrawal.
            high = Math.Max(required, decimal.Floor((amount + Math.Max(equipment.Policy.Allowance(amount, equipment.Policy.Surplus), 5m)) / perUnit));
        }

        var split = Math.Min(maximumBatch, required);
        var actionCache = new Dictionary<decimal, int>();
        var scoringBudget = Math.Min(batchCostBudget, MaximumBatchCostEvaluationsPerRoute);
        var startingScoringBudget = scoringBudget;
        if (equipment.UsesMachines && scoringBudget > 0)
        {
            var requested = required;
            if (keepExactTarget && target)
                low = high = requested;
            var baseSplit = BestSplit(requested);
            var baseline = baseSplit.Cost;
            var best = baseSplit;
            var bestUnits = requested;
            foreach (var candidate in CandidateUnits(low, high, requested, 24).Distinct())
            {
                if (scoringBudget <= 0)
                    break;
                if (candidate == requested)
                    continue;

                var proposal = BestSplit(candidate);
                if (baseline - proposal.Cost < equipment.Policy.MinimumSavings)
                    continue;

                var delta = Math.Abs(candidate * perUnit - amount);
                var bestDelta = Math.Abs(bestUnits * perUnit - amount);
                if (proposal.Cost < best.Cost || proposal.Cost == best.Cost &&
                    (delta < bestDelta || delta == bestDelta && candidate > bestUnits))
                {
                    best = proposal;
                    bestUnits = candidate;
                }
            }

            required = bestUnits;
            split = best.Size;
        }

        batchCostBudget -= startingScoringBudget - scoringBudget;

        var remainder = required % split;
        var fullBatches = (int) decimal.Floor(required / split);
        var batchCount = fullBatches + (remainder > 0 ? 1 : 0);
        // Every practical batch starts with a measured dose. Do not spend residue from another batch.
        inputs = baseInputs.Select(input => input with
        {
            Amount = input.Amount * (input.Catalyst ? batchCount : required),
        }).ToArray();
        products = ScaleProducts(required);
        if (inputs.Any(input => !IsRepresentable(input.Amount))
            || products.Any(product => !IsRepresentable(product.Quantity)))
            return false;
        output = required * perUnit;
        batches = remainder == 0
            ? [MakeBatch(fullBatches, split)]
            : [MakeBatch(fullBatches, split), MakeBatch(1, remainder)];
        return true;

        (decimal Size, long Cost) BestSplit(decimal units)
        {
            var full = Math.Min(maximumBatch, units);
            var bestSize = full;
            var bestCost = Cost(full, units);
            // Nearby capacities and balanced divisions are the most likely practical choices.
            // Keep the search finite even when many orders share a deep route.
            for (var n = 1; n <= 6 && full - n >= 1 && scoringBudget > 0; n++)
                Consider(full - n);
            var count = decimal.Ceiling(units / full);
            for (var n = 0; n < 8 && scoringBudget > 0; n++)
                Consider(decimal.Floor(units / (count + n)));

            // Consider machine doses away from the vessel boundary as well.
            foreach (var input in baseInputs)
            {
                if (scoringBudget <= 0)
                    break;
                if (input.Catalyst || !IsPotentialMachineInput(input.Id))
                    continue;
                foreach (var button in _stockReagents.Contains(input.Id)
                             ? NanoChemDoses.DispenserButtons : NanoChemDoses.ChemMasterButtons)
                {
                    var size = button / input.Amount;
                    if (size == decimal.Truncate(size))
                        Consider(size);
                    if (scoringBudget <= 0)
                        break;
                }
            }
            return (bestSize, bestCost);

            void Consider(decimal size)
            {
                if (size < 1 || size >= full)
                    return;
                var cost = Cost(size, units);
                var hasTail = units % size != 0;
                var bestHasTail = units % bestSize != 0;
                if (cost < bestCost || cost == bestCost && (!hasTail && bestHasTail ||
                    hasTail == bestHasTail && size > bestSize))
                {
                    bestSize = size;
                    bestCost = cost;
                }
            }
        }

        long Cost(decimal size, decimal units)
        {
            scoringBudget--;
            var count = (long) decimal.Floor(units / size);
            var tail = units % size;
            return count * Actions(size) + (tail > 0 ? Actions(tail) : 0);
        }

        bool IsPotentialMachineInput(string reagent) =>
            equipment.Dispenser && _stockReagents.Contains(reagent) ||
            equipment.ChemMaster && !_stockReagents.Contains(reagent) && _recipes.ContainsKey(reagent);

        int Actions(decimal size)
        {
            if (actionCache.TryGetValue(size, out var saved))
                return saved;
            var actions = BatchActions(baseInputs, size, equipment, recipe.Products.Length);
            // Bound cache growth on recipes with excessive volumes.
            if (actionCache.Count < 256)
                actionCache.Add(size, actions);
            return actions;
        }

        Ingredient[] ScaleInputs(decimal multiplier) => baseInputs.Select(input =>
            input.Catalyst ? input : input with { Amount = input.Amount * multiplier }).ToArray();
        Amount[] ScaleProducts(decimal multiplier) => baseProducts.Select(product =>
            product with { Quantity = product.Quantity * multiplier }).ToArray();
        Batch MakeBatch(int repeat, decimal multiplier) => new(repeat, multiplier * perUnit,
            reserve + multiplier * peakPerUnit, ScaleInputs(multiplier), ScaleProducts(multiplier));
    }

    private static IEnumerable<decimal> CandidateUnits(decimal low, decimal high, decimal around, int limit)
    {
        if (high <= low)
            yield break;

        for (var i = 0; i < limit; i++)
        {
            var candidate = low + decimal.Floor((high - low) * i / (limit - 1));
            if (candidate >= low && candidate <= high)
                yield return candidate;
        }
        for (var i = -10; i <= 10; i++)
        {
            var candidate = around + i;
            if (candidate >= low && candidate <= high)
                yield return candidate;
        }
    }

    private long StepActions(Step step, Equipment equipment) =>
        step.Batches?.Sum(batch => (long) batch.Repeat * BatchActions(batch.Inputs, 1m,
            equipment, batch.Products.Length, batch.InputSources)) ?? 0L;

    private int BatchActions(Ingredient[] inputs, decimal multiplier, Equipment equipment, int products,
        IReadOnlyDictionary<string, SupplySource[]>? sources = null)
    {
        var actions = 1; // Preparing or swapping the reaction vessel.
        foreach (var input in inputs)
        {
            var dose = input.Catalyst ? input.Amount : input.Amount * multiplier;
            if (sources != null && sources.TryGetValue(input.Id, out var actual))
            {
                if (equipment.ChemMaster)
                {
                    // The ChemMaster combines earlier production into one metered reagent stock.
                    var buffered = actual.Where(source => source.StepIndex.HasValue).Sum(source => source.Quantity);
                    if (buffered > 0)
                        AddSource(buffered, true);
                    if (dose > buffered)
                        AddSource(dose - buffered, false);
                }
                else
                {
                    foreach (var source in actual)
                        AddSource(source.Quantity, source.StepIndex.HasValue);
                }
            }
            else
            {
                // Externally sourced reagents without production routes are not in the ChemMaster buffer.
                AddSource(dose, !_stockReagents.Contains(input.Id) && _recipes.ContainsKey(input.Id));
            }

            void AddSource(decimal amount, bool produced)
            {
                var fromDispenser = !produced && equipment.Dispenser && _stockReagents.Contains(input.Id);
                var fromBuffer = produced && equipment.ChemMaster;
                if (decimal.Truncate(amount) != amount || !fromDispenser && !fromBuffer)
                {
                    actions += equipment.Policy.TransferCost;
                    return;
                }

                actions += NanoChemDoses.Actions(amount, fromBuffer) + (fromBuffer ? 1 : 0);
                if (equipment.IncompatibleSlot)
                    actions += equipment.Policy.TransferCost;
            }
        }

        if (products > 1 || inputs.Any(input => input.Catalyst))
            actions += equipment.Policy.TransferCost;
        if (!equipment.IncompatibleSlot && SelectTrigger(inputs, multiplier, equipment, sources).Kind == TriggerKind.Staged)
            actions += equipment.Policy.SecondVessel ? equipment.Policy.TransferCost : equipment.Policy.TransferCost * 2;
        return actions;
    }

    /// <summary>Chooses the same last addition for route scoring and the recipe card.</summary>
    internal BatchTrigger SelectTrigger(Batch batch, Equipment equipment) =>
        SelectTrigger(batch.Inputs, 1, equipment, batch.InputSources);

    private BatchTrigger SelectTrigger(Ingredient[] inputs, decimal multiplier, Equipment equipment,
        IReadOnlyDictionary<string, SupplySource[]>? sources)
    {
        if (!equipment.UsesMachines || inputs.Length < 2)
            return default;

        var hasMachineInput = false;
        BatchTrigger chosen = default;
        var chosenDose = 0m;
        foreach (var input in inputs)
        {
            var dose = input.Catalyst ? input.Amount : input.Amount * multiplier;
            var stocked = _stockReagents.Contains(input.Id);
            var produced = 0m;
            if (sources != null && sources.TryGetValue(input.Id, out var actual))
            {
                foreach (var source in actual)
                {
                    if (source.StepIndex.HasValue)
                        produced += source.Quantity;
                }
            }
            else if (!stocked && _recipes.ContainsKey(input.Id))
            {
                produced = dose;
            }

            var external = dose - produced;
            var fromDispenser = external > 0 && stocked && equipment.Dispenser &&
                                decimal.Truncate(external) == external;
            var fromBuffer = produced > 0 && equipment.ChemMaster && decimal.Truncate(produced) == produced;
            hasMachineInput |= fromDispenser || fromBuffer;
            if (input.Catalyst)
                continue;

            var kind = TriggerKind.None;
            var oneButton = produced == 0 && fromDispenser && NanoChemDoses.IsSingle(dose, false) ||
                            external == 0 && fromBuffer && NanoChemDoses.IsSingle(dose, true);
            if (!equipment.IncompatibleSlot && oneButton)
                kind = TriggerKind.SingleMachine;
            else if ((equipment.MaxPour ?? equipment.TriggerMaxPour) is not { } limit || dose <= limit)
                kind = produced == 0 && !fromDispenser ? TriggerKind.External : TriggerKind.Staged;

            if ((int) kind > (int) chosen.Kind || kind != TriggerKind.None && kind == chosen.Kind && dose > chosenDose)
            {
                chosen = new BatchTrigger(input.Id, kind);
                chosenDose = dose;
            }
        }

        return hasMachineInput ? chosen : default;
    }

    internal enum TriggerKind : byte
    {
        None,
        Staged,
        External,
        SingleMachine,
    }

    internal readonly record struct BatchTrigger(string? Id, TriggerKind Kind);

    private static long Gcd(long left, long right)
    {
        while (right != 0)
            (left, right) = (right, left % right);
        return left;
    }

    private static decimal RoundUp(decimal value) => decimal.Ceiling(value * 100) / 100;
    private static decimal RoundDown(decimal value) => decimal.Floor(value * 100) / 100;

    private static Batch[] AllocateBatches(Batch[] batches, IReadOnlyDictionary<string, SupplySource[]> inputs)
    {
        var result = new List<Batch>(batches.Length);
        var cursors = new Dictionary<string, SupplyCursor>(StringComparer.Ordinal);
        foreach (var (id, sources) in inputs)
            cursors.Add(id, new SupplyCursor(sources));

        foreach (var batch in batches)
        {
            var remaining = batch.Repeat;
            while (remaining > 0)
            {
                var repeat = remaining;
                foreach (var ingredient in batch.Inputs)
                    repeat = Math.Min(repeat, cursors[ingredient.Id].WholePortions(ingredient.Amount));

                // Repeated identical portions stay compressed. Only a source boundary can split a group.
                var assigned = new Dictionary<string, SupplySource[]>(StringComparer.Ordinal);
                foreach (var ingredient in batch.Inputs)
                {
                    var amounts = new List<SupplySource>();
                    cursors[ingredient.Id].Take(repeat * ingredient.Amount, amounts);
                    if (repeat > 1)
                        amounts[0] = amounts[0] with { Quantity = ingredient.Amount };

                    assigned.Add(ingredient.Id, amounts.ToArray());
                }

                result.Add(batch with { Repeat = repeat, InputSources = assigned });
                remaining -= repeat;
            }
        }

        return result.ToArray();
    }

    private static IReadOnlyList<Order> ConsolidateSteps(List<PendingStep> steps, List<OrderRange> ranges, bool merge)
    {
        var orders = new List<Order>(ranges.Count);
        var mergeTargets = new Dictionary<(string Recipe, string Product), (int Index, List<Step> Steps, int Position)>();
        var providers = Enumerable.Range(0, steps.Count).ToArray();
        foreach (var range in ranges)
        {
            var result = new List<Step>(range.End - range.Start);
            for (var index = range.Start; index < range.End; index++)
            {
                var current = steps[index];
                var key = (current.Step.Recipe.Id, current.Step.Output.Id);
                if (merge && !current.IsTarget && mergeTargets.TryGetValue(key, out var target) && current.Prerequisite < target.Index
                    && TryMerge(target.Steps[target.Position], current.Step, out var merged))
                {
                    providers[index] = target.Index;
                    target.Steps[target.Position] = merged;
                    continue;
                }

                if (merge && !current.IsTarget)
                    mergeTargets[key] = (index, result, result.Count);
                result.Add(current.Step);
            }

            orders.Add(new Order(range.Target, result, range.PlannedQuantity, range.DeliverySources));
        }

        if (!merge)
            return orders;

        SupplySource[] Remap(SupplySource[] sources) => sources
            .GroupBy(source => source.StepIndex is { } index ? providers[index] : (int?) null)
            .Select(group => new SupplySource(group.Key, group.Sum(source => source.Quantity)))
            .ToArray();

        return orders.Select(order => order with
        {
            Steps = order.Steps.Select(step => step with
            {
                InputSources = step.InputSources?.ToDictionary(pair => pair.Key, pair => Remap(pair.Value), StringComparer.Ordinal),
            }).ToArray(),
            DeliverySources = order.DeliverySources is { } delivery ? Remap(delivery) : null,
        }).ToArray();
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

        var sources = new Dictionary<string, SupplySource[]>(StringComparer.Ordinal);
        for (var i = 0; i < inputs.Length; i++)
        {
            var id = inputs[i].Id;
            var firstSources = first.InputSources![id];
            var secondSources = second.InputSources![id];
            sources.Add(id, inputs[i].Catalyst
                ? (first.Inputs[i].Amount >= second.Inputs[i].Amount ? firstSources : secondSources)
                : [.. firstSources, .. secondSources]);
        }

        result = first with
        {
            Output = first.Output with { Quantity = output },
            Inputs = inputs,
            Products = products,
            Used = (first.Used ?? first.Output.Quantity) + (second.Used ?? second.Output.Quantity),
            InputSources = sources,
        };
        return true;
    }

    private readonly record struct YieldRange(decimal Low, decimal High);
    private sealed record PendingStep(Step Step, int Prerequisite, bool IsTarget);
    private readonly record struct OrderRange(Amount Target, int Start, int End, decimal? PlannedQuantity,
        SupplySource[] DeliverySources);

    private sealed class PlanningState
    {
        public Dictionary<string, decimal> Stock { get; private init; } = new(StringComparer.Ordinal);
        public Dictionary<string, SupplySource[]> Surplus { get; private init; } = new(StringComparer.Ordinal);
        public Dictionary<string, SupplySource[]> Catalysts { get; private init; } = new(StringComparer.Ordinal);

        // Source arrays are replaced, never mutated, so speculative branches can share them.
        public PlanningState Clone() => new()
        {
            Stock = new Dictionary<string, decimal>(Stock, StringComparer.Ordinal),
            Surplus = new Dictionary<string, SupplySource[]>(Surplus, StringComparer.Ordinal),
            Catalysts = new Dictionary<string, SupplySource[]>(Catalysts, StringComparer.Ordinal),
        };
    }

    private sealed class SupplyCursor(SupplySource[] sources)
    {
        private int _index;
        private decimal _remaining = sources.Length > 0 ? sources[0].Quantity : 0;

        public int WholePortions(decimal amount) => (int) Math.Max(1, decimal.Floor(_remaining / amount));

        public void Take(decimal requested, List<SupplySource> destination)
        {
            while (requested > 0 && _index < sources.Length)
            {
                var taken = Math.Min(requested, _remaining);
                destination.Add(sources[_index] with { Quantity = taken });
                requested -= taken;
                _remaining -= taken;
                if (_remaining == 0)
                {
                    _index++;
                    _remaining = _index < sources.Length ? sources[_index].Quantity : 0;
                }
            }
        }

        public SupplySource[] TakeRemaining()
        {
            if (_index == sources.Length)
                return [];

            var remainder = sources[_index..];
            remainder[0] = remainder[0] with { Quantity = _remaining };
            return remainder;
        }
    }

    internal sealed record Recipe(string Id, Ingredient[] Inputs, Amount[] Products, float MinTemperature,
        float MaxTemperature, string[] Mixers, bool Quantized, bool Source, int Priority = 0);
    internal readonly record struct Amount(string Id, decimal Quantity);
    internal readonly record struct Ingredient(string Id, decimal Amount, bool Catalyst);
    internal readonly record struct Equipment(bool WholeUnits, decimal? Capacity, bool Dispenser = false,
        bool ChemMaster = false, NanoChemSettings? Settings = null, bool IncompatibleSlot = false, decimal? MaxPour = null,
        decimal? TriggerMaxPour = null)
    {
        public bool Enabled => WholeUnits || Capacity != null;
        public bool UsesMachines => Dispenser || ChemMaster;
        public bool DiscardsSurplus => Settings.HasValue && !ChemMaster;
        public NanoChemSettings Policy => Settings ?? NanoChemSettings.Standard;
    }
    /// <summary>
    /// A withdrawal from a producing step, or from external stock when the step index is null.
    /// </summary>
    internal readonly record struct SupplySource(int? StepIndex, decimal Quantity);

    internal sealed record Batch(int Repeat, decimal Output, decimal Peak, Ingredient[] Inputs, Amount[] Products,
        IReadOnlyDictionary<string, SupplySource[]>? InputSources = null);
    internal sealed record Step(Recipe Recipe, Amount Output, Ingredient[] Inputs, Amount[] Products, Batch[]? Batches = null,
        decimal? Used = null, IReadOnlyDictionary<string, SupplySource[]>? InputSources = null, int Index = -1);
    internal sealed record Order(Amount Target, IReadOnlyList<Step> Steps, decimal? PlannedQuantity = null,
        SupplySource[]? DeliverySources = null);
    /// <summary>
    /// Totals the withdrawals from earlier stages of a practical order, including all catalyst doses.
    /// </summary>
    internal static Dictionary<string, decimal> BufferWithdrawals(Order order)
    {
        var totals = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var step in order.Steps)
        {
            if (step.InputSources == null)
                continue;

            foreach (var (id, sources) in step.InputSources)
            {
                foreach (var source in sources)
                {
                    if (source.StepIndex.HasValue)
                        totals[id] = totals.GetValueOrDefault(id) + source.Quantity;
                }
            }
        }

        return totals;
    }

    internal long EstimateActions(Order order, Equipment equipment) => order.Steps.Sum(step => StepActions(step, equipment));
    internal sealed record Plan(IReadOnlyDictionary<string, decimal> Stock, IReadOnlyDictionary<string, decimal> Catalysts,
        IReadOnlyList<Order> Orders, IReadOnlySet<string> Incomplete);
}
