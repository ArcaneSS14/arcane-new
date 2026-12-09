using System.Linq;

namespace Content.Client._Arcane.Chemistry;

/// <summary>Breaks an exact whole-unit dose into buttons on a dispenser or transfer machine.</summary>
internal static class NanoChemDoses
{
    // Use bounded work even for orders with large or unusual reagent ratios.
    private const int TailLimit = 1024;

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
