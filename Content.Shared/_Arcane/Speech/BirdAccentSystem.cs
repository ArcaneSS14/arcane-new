using System.Text;
using Content.Shared.Speech.EntitySystems;
using Robust.Shared.Random;

namespace Content.Shared._Arcane.Speech;

public sealed partial class BirdAccentSystem : RelayAccentSystem<BirdAccentComponent>
{
    [Dependency] private readonly IRobustRandom _random = default!;

    private static readonly Dictionary<char, string[]> CharMap = new()
    {
        { 'k', new[] { "k", "kik" } },
        { 'K', new[] { "K", "Kik" } },
        { 'ч', new[] { "ч", "чич" } },
        { 'Ч', new[] { "Ч", "Чич" } },
        { 'к', new[] { "к", "кик" } },
        { 'К', new[] { "К", "Кик" } },
    };

    public override string Accentuate(string message, Entity<BirdAccentComponent>? ent = null)
    {
        if (string.IsNullOrEmpty(message))
            return message;

        var sb = new StringBuilder(message.Length);
        foreach (var c in message)
        {
            if (CharMap.TryGetValue(c, out var options))
                sb.Append(_random.Pick(options));
            else
                sb.Append(c);
        }

        return sb.ToString();
    }
}