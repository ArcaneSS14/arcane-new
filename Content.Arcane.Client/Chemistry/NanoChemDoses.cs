using System.Linq;
using Content.Shared.Chemistry;

namespace Content.Arcane.Client.Chemistry;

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
            return _actions[target] + extra + (extra > 0 && _selectCost != 0 && !UsesLargestButton(target) ? _selectCost : 0);
        }

        private bool UsesLargestButton(int target)
        {
            // Trace the chosen tail: its entry for the largest button is indexed by the
            // remaining dose after subtracting the smaller buttons, not by the full tail.
            for (var i = _buttons.Length - 1; i > 0 && target > 0; i--)
                target -= _counts[target, i] * _buttons[i];
            return _counts[target, 0] > 0;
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
}
