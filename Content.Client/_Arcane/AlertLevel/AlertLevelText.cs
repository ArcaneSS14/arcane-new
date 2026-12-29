using System.Linq;
using Content.Shared.AlertLevel;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.AlertLevel;

internal static class AlertLevelText
{
    public static string FormatColoredNames(IPrototypeManager prototypeManager, IEnumerable<ProtoId<AlertLevelPrototype>> alerts)
    {
        var codes = alerts.Select(id => prototypeManager.Index(id))
            .GroupBy(alert => alert.LocalizedName)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var color = group.First().Color;
                var linear = Color.FromSrgb(color);
                var luminance = 0.2126f * linear.R + 0.7152f * linear.G + 0.0722f * linear.B;

                // Adjust only dark colors to stay readable against the dark tooltip background.
                const float minimumLuminance = 0.27f;
                if (luminance < minimumLuminance)
                {
                    color = Color.ToSrgb(Color.InterpolateBetween(linear, Color.White,
                        (minimumLuminance - luminance) / (1f - luminance)));
                }

                return $"[color={color.ToHex()}]{FormattedMessage.EscapeText(group.Key)}[/color]";
            });

        return string.Join(", ", codes);
    }
}
