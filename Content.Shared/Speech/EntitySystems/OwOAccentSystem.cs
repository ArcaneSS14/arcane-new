using System.Collections.Frozen;
using Content.Shared.Random.Helpers;
using Content.Shared.Speech.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using System.Text.RegularExpressions; // Arcane

namespace Content.Shared.Speech.EntitySystems;

public sealed partial class OwOAccentSystem : RelayAccentSystem<OwOAccentComponent>
{
    private static readonly Regex RussianYouRegex = new(@"\b([Тт])([Ыы])\b"); // Arcane

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    private static readonly IReadOnlyList<string> Faces =
    [
        " (•`ω´•)", " ;;w;;", " owo", " UwU", " >w<", " ^w^",
    ];

    private static readonly FrozenDictionary<string, string> SpecialWords =
        new Dictionary<string, string>
        {
            { "you", "wu" },
        }.ToFrozenDictionary();

    public override string Accentuate(string message, Entity<OwOAccentComponent>? ent = null)
    {
        var random = ent.HasValue
            ? SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent.Value))
            : _random;

        foreach (var (word, repl) in SpecialWords)
        {
            message = message.Replace(word, repl);
        }

        // Arcane-Start
        message = RussianYouRegex.Replace(message,
            m => m.Value[..1] + (m.Value[1] == 'Ы' ? "И" : "и"));
        message = message.Replace('р', 'в').Replace('Р', 'В').Replace('л', 'в').Replace('Л', 'В');
        // Arcane-End
        return message.Replace("!", random.Pick(Faces))
            .Replace("r", "w")
            .Replace("R", "W")
            .Replace("l", "w")
            .Replace("L", "W");
    }
}
