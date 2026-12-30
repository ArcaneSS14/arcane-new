using System.Text.RegularExpressions; // Arcane
using System.Collections.Frozen;
using Content.Shared.Random.Helpers;
using Content.Shared.Speech.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.Speech.EntitySystems;

public sealed partial class BarkAccentSystem : RelayAccentSystem<BarkAccentComponent>
{
    // Arcane-Start
    private static readonly Regex CyrillicRegex = new("[А-Яа-яЁё]");
    private static readonly Regex RussianBarkRegex = new(@"\b(угу|ах)\b", RegexOptions.IgnoreCase);
    // Arcane-End

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    private static readonly IReadOnlyList<string> Barks =
    [
        " Woof!", " WOOF", " wof-wof",
    ];

    private static readonly IReadOnlyList<string> RussianBarks = [" Гав!", " ГАВ", " вуф-вуф"]; // Arcane
    private static readonly FrozenDictionary<string, string> SpecialWords =
        new Dictionary<string, string>
        {
            { "ah", "arf" },
            { "Ah", "Arf" },
            { "oh", "oof" },
            { "Oh", "Oof" },
        }.ToFrozenDictionary();

    public override string Accentuate(string message, Entity<BarkAccentComponent>? ent = null)
    {
        var random = ent.HasValue
            ? SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent.Value))
            : _random;

        foreach (var (word, repl) in SpecialWords)
        {
            message = message.Replace(word, repl);
        }

        // Arcane-Edit-Start
        var barks = Barks;
        if (CyrillicRegex.IsMatch(message))
        {
            barks = RussianBarks;
            message = message.Replace('л', 'р').Replace('Л', 'Р');
            message = RussianBarkRegex.Replace(message, m =>
            {
                var bark = m.Length == 3 ? "вуф" : "гав";
                return m.Value == m.Value.ToUpperInvariant() ? bark.ToUpperInvariant()
                    : char.IsUpper(m.Value[0]) ? char.ToUpperInvariant(bark[0]) + bark[1..] : bark;
            });
        }
        return message.Replace("!", random.Pick(barks))
            .Replace("l", "r")
            .Replace("L", "R");
        // Arcane-Edit-End
    }
}
