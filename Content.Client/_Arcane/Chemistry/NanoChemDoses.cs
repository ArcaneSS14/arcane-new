using System.Linq;
using Content.Shared.Chemistry;

namespace Content.Client._Arcane.Chemistry;

/// <summary>
/// Breaks an exact whole-unit dose into buttons on a dispenser or transfer machine.
/// </summary>
internal static class NanoChemDoses
{
    // Use bounded work even for orders with large or unusual reagent ratios.
    private const int TailLimit = 1024;

    internal static readonly int[] DispenserButtons = Enum.GetValues<ReagentDispenserDispenseAmount>()
        .Where(value => value != ReagentDispenserDispenseAmount.Max)
        .Select(value => (int) value).Distinct().OrderDescending().ToArray();
    internal static readonly int[] ChemMasterButtons = Enum.GetValues<ChemMasterReagentAmount>()
        .Where(value => value != ChemMasterReagentAmount.All)
        .Select(value => (int) value).Distinct().OrderDescending().ToArray();

    private static readonly DoseTable Dispenser = new(DispenserButtons, 1);
    private static readonly DoseTable ChemMaster = new(ChemMasterButtons, 0);

    public static bool IsSingle(decimal amount, bool fromBuffer) =>
        amount == decimal.Truncate(amount) && (fromBuffer ? ChemMasterButtons : DispenserButtons).Contains((int) amount);

    public static int Actions(decimal amount, bool fromBuffer) => (fromBuffer ? ChemMaster : Dispenser).Actions((int) amount);
    public static (int Button, int Repeat)[] Split(decimal amount, bool fromBuffer) =>
        (fromBuffer ? ChemMaster : Dispenser).Split((int) amount);

    // Per machine, precompute bounded optimal plans. A dose change costs an action on the
    // dispenser (not the buffer); at a tie prefer fewer distinct buttons.
    private sealed class DoseTable
    {
        private readonly int[] _buttons;
        private readonly int _selectCost;
        private readonly int[,] _counts;
        private readonly int[] _actions = new int[TailLimit + 1];

        public DoseTable(int[] buttons, int selectCost)
        {
            _buttons = buttons;
            _selectCost = selectCost;
            _counts = new int[TailLimit + 1, buttons.Length];
            var previous = new (int Actions, int Buttons)[TailLimit + 1];
            for (var n = 1; n <= TailLimit; n++)
                previous[n] = (10000000, 0);

            for (var i = 0; i < buttons.Length; i++)
            {
                var current = ((int Actions, int Buttons)[]) previous.Clone();
                var usingButton = new (int Actions, int Buttons, int Repeat)[TailLimit + 1];
                var button = buttons[i];
                for (var n = button; n <= TailLimit; n++)
                {
                    var prefix = previous[n - button];
                    var best = (Actions: prefix.Actions + 1 + selectCost, Buttons: prefix.Buttons + 1, Repeat: 1);
                    var extend = usingButton[n - button];
                    if (extend.Repeat > 0 && (extend.Actions + 1, extend.Buttons).CompareTo((best.Actions, best.Buttons)) <= 0)
                        best = (extend.Actions + 1, extend.Buttons, extend.Repeat + 1);

                    usingButton[n] = best;
                    if ((best.Actions, best.Buttons).CompareTo(current[n]) < 0)
                    {
                        current[n] = (best.Actions, best.Buttons);
                        _counts[n, i] = best.Repeat;
                    }
                }
                previous = current;
            }

            for (var n = 1; n <= TailLimit; n++)
                _actions[n] = previous[n].Actions;
        }

        public int Actions(int target)
        {
            var extra = Reduce(ref target);
            return _actions[target] + extra + (extra > 0 ? _selectCost : 0);
        }

        public (int Button, int Repeat)[] Split(int target)
        {
            var counts = new int[_buttons.Length];
            counts[0] = Reduce(ref target);
            for (var i = counts.Length - 1; i >= 0 && target > 0; i--)
            {
                var count = _counts[target, i];
                counts[i] += count;
                target -= count * _buttons[i];
            }

            return _buttons.Select((button, index) => (Button: button, Repeat: counts[index]))
                .Where(dose => dose.Repeat > 0).ToArray();
        }

        private int Reduce(ref int target)
        {
            if (target <= TailLimit)
                return 0;
            var extra = (target - TailLimit + _buttons[0] - 1) / _buttons[0];
            target -= extra * _buttons[0];
            return extra;
        }
    }

    public static bool TrySplit(decimal amount, IReadOnlyList<int> buttons, out (int Button, int Repeat)[] doses)
    {
        doses = [];
        if (amount < 1 || amount > 1000000m || decimal.Truncate(amount) != amount ||
            buttons.Count == 0 || buttons[^1] != 1)
            return false;

        var target = (int) amount;
        var counts = new int[buttons.Count];
        if (target > TailLimit)
        {
            counts[0] = (target - TailLimit + buttons[0] - 1) / buttons[0];
            target -= counts[0] * buttons[0];
        }

        // Every supported machine has a 1-unit button; ties prefer the larger click.
        var costs = new int[target + 1];
        var picks = new int[target + 1];
        for (var n = 1; n <= target; n++)
        {
            costs[n] = int.MaxValue;
            for (var i = 0; i < buttons.Count; i++)
            {
                var button = buttons[i];
                if (button > n || costs[n - button] + 1 >= costs[n])
                    continue;
                costs[n] = costs[n - button] + 1;
                picks[n] = i;
            }
        }

        while (target > 0)
        {
            var pick = picks[target];
            counts[pick]++;
            target -= buttons[pick];
        }
        doses = buttons.Select((button, index) => (Button: button, Repeat: counts[index]))
            .Where(item => item.Repeat != 0).ToArray();
        return true;
    }
}
