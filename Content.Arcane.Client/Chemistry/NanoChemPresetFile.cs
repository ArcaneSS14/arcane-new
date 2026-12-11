using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Content.Arcane.Shared.Chemistry;

namespace Content.Arcane.Client.Chemistry;

/// <summary>
/// A bounded, flat JSON schema with only known property names, integers and Booleans.
/// </summary>
internal static class NanoChemPresetFile
{
    public const int MaximumBytes = 2048;

    public static async Task<NanoChemSettings?> ReadAsync(Stream file, CancellationToken token)
    {
        var buffer = new byte[MaximumBytes + 1];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await file.ReadAsync(buffer.AsMemory(total), token);
            if (read == 0)
                break;
            total += read;
        }

        if (total == 0 || total > MaximumBytes)
            return null;

        return Parse(Encoding.UTF8.GetString(buffer, 0, total));
    }

    private static NanoChemSettings? Parse(string text)
    {
        var position = text[0] == '\uFEFF' ? 1 : 0;
        var seen = 0;
        var settings = default(NanoChemSettings);
        if (!Take('{'))
            return null;
        for (var field = 0; field < 8; field++)
        {
            if (field != 0 && !Take(',') || !Take('"'))
                return null;
            var start = position;
            while (position < text.Length && text[position] is >= 'A' and <= 'Z' or >= 'a' and <= 'z')
                position++;
            var key = text[start..position];
            // Property names in this format are fixed ASCII words; no escapes or prefixes.
            if (position == text.Length || text[position++] != '"' || !Take(':'))
                return null;
            var index = key switch
            {
                "version" => 0, "unit" => 1, "shortfall" => 2, "surplus" => 3,
                "minimumSavings" => 4, "transferCost" => 5, "secondVessel" => 6, "atLeastRequested" => 7,
                _ => -1,
            };
            if (index < 0 || (seen & (1 << index)) != 0)
                return null;
            seen |= 1 << index;

            SkipWhitespace();
            var value = 0;
            if (index >= 6)
            {
                if (TryLiteral("true"))
                    value = 1;
                else if (!TryLiteral("false"))
                    return null;
            }
            else
            {
                if (position == text.Length || text[position] is < '0' or > '9')
                    return null;
                if (text[position] == '0')
                    position++;
                else
                {
                    while (position < text.Length && text[position] is >= '0' and <= '9')
                    {
                        value = value * 10 + text[position++] - '0';
                        if (value > byte.MaxValue)
                            return null;
                    }
                }
            }

            if (index == 0 && value != 1)
                return null;
            settings = index switch
            {
                1 => settings with { ToleranceUnit = (NanoChemToleranceUnit) value },
                2 => settings with { Shortfall = (byte) value },
                3 => settings with { Surplus = (byte) value },
                4 => settings with { MinimumSavings = (byte) value },
                5 => settings with { TransferCost = (byte) value },
                6 => settings with { SecondVessel = value == 1 },
                7 => settings with { AtLeastRequested = value == 1 },
                _ => settings,
            };
        }

        if (!Take('}'))
            return null;
        SkipWhitespace();
        return position == text.Length && settings.IsValid ? settings : null;

        void SkipWhitespace()
        {
            while (position < text.Length && text[position] is ' ' or '\t' or '\n' or '\r')
                position++;
        }

        bool Take(char expected)
        {
            SkipWhitespace();
            if (position == text.Length || text[position] != expected)
                return false;
            position++;
            return true;
        }

        bool TryLiteral(string literal)
        {
            if (position + literal.Length > text.Length ||
                string.CompareOrdinal(text, position, literal, 0, literal.Length) != 0)
                return false;
            position += literal.Length;
            return true;
        }
    }

    public static async Task WriteAsync(Stream file, NanoChemSettings settings, CancellationToken token)
    {
        if (!settings.IsValid)
            throw new ArgumentOutOfRangeException(nameof(settings));

        var text = $$"""
            {
              "version": 1,
              "unit": {{Format((byte) settings.ToleranceUnit)}},
              "shortfall": {{Format(settings.Shortfall)}},
              "surplus": {{Format(settings.Surplus)}},
              "minimumSavings": {{Format(settings.MinimumSavings)}},
              "transferCost": {{Format(settings.TransferCost)}},
              "secondVessel": {{Boolean(settings.SecondVessel)}},
              "atLeastRequested": {{Boolean(settings.AtLeastRequested)}}
            }
            """;
        await file.WriteAsync(Encoding.UTF8.GetBytes(text).AsMemory(), token);

        static string Format(byte number) => number.ToString(CultureInfo.InvariantCulture);
        static string Boolean(bool value) => value ? "true" : "false";
    }
}
