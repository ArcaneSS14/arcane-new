using System.Collections.Frozen;
using Content.Shared.Random.Helpers;
using Content.Shared.Speech.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.Speech.EntitySystems;

public sealed partial class BarkAccentSystem : RelayAccentSystem<BarkAccentComponent>
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    private static readonly IReadOnlyList<string> Barks =
    [
        " Woof!", " WOOF", " wof-wof",
    ];

    // Arcane-start:
    private static readonly IReadOnlyList<string> RussianBarks = [" Гав!", " ГАВ", " вуф-вуф"];
    // Arcane-end.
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

//        return message.Replace("!", random.Pick(Barks)) // Commented by Arcane
        // Arcane-start:
        var barks = Barks;
        if (System.Text.RegularExpressions.Regex.IsMatch(message, "[А-Яа-яЁё]"))
        {
            barks = RussianBarks;
            message = message.Replace('л', 'р').Replace('Л', 'Р');
            message = System.Text.RegularExpressions.Regex.Replace(message, @"\b(угу|ах)\b", m =>
            {
                var bark = m.Length == 3 ? "вуф" : "гав";
                return m.Value == m.Value.ToUpperInvariant() ? bark.ToUpperInvariant()
                    : char.IsUpper(m.Value[0]) ? char.ToUpperInvariant(bark[0]) + bark[1..] : bark;
            }, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }
        return message.Replace("!", random.Pick(barks))
        // Arcane-end.
            .Replace("l", "r")
            .Replace("L", "R");
    }
}
