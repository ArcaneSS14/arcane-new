using System.Linq;
using System.Text.Json;
using Content.Arcane.Common.Preferences;
using System.Text.Json.Serialization; // Arcane

namespace Content.Server.Database;

/// <summary>
/// Stores <see cref="CharacterCustomization"/> in the profile table. The hair gradient goes into one JSON column.
/// </summary>
public static class CharacterCustomizationDb
{
    // Arcane-Start
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };
    // Arcane-End

    private sealed class GradientData
    {
        public List<string> Colors { get; set; } = [];
        public HairGradientStyle Style { get; set; }
        public float Offset { get; set; } = 0.5f;
        public bool WingTipsEnabled { get; set; }
        public string? WingTipColor { get; set; }
    }

    public static void Write(Profile profile, CharacterCustomization customization)
    {
        profile.CustomSpeciesName = customization.CustomSpeciesName;
        profile.HairGradientEnabled = customization.HairGradientEnabled;
        profile.HairGradientData = JsonSerializer.Serialize(new GradientData
        {
            Colors = customization.HairGradientColors.Select(c => c.ToHex()).ToList(),
            Style = customization.HairGradientStyle,
            Offset = customization.HairGradientOffset,
            WingTipsEnabled = customization.WingTipsEnabled,
            WingTipColor = customization.WingTipColor.ToHex(),
        }); // Arcane-Edit: string enum names > numeric values readable by previous builds.
    }

    public static CharacterCustomization Read(Profile profile)
    {
        var customization = new CharacterCustomization
        {
            CustomSpeciesName = profile.CustomSpeciesName ?? string.Empty,
            HairGradientEnabled = profile.HairGradientEnabled,
        };

        if (string.IsNullOrEmpty(profile.HairGradientData))
            return customization;

        try
        {
            var data = JsonSerializer.Deserialize<GradientData>(profile.HairGradientData, JsonOptions); // Arcane-Edit: default options > JsonOptions
            if (data == null)
                return customization;

            var colors = new List<Color>();
            // Arcane-Edit-Start: nullable input is possible in legacy JSON
            foreach (var hex in data.Colors ?? [])
            {
                if (hex is not null && Color.TryFromHex(hex.Trim(), out var color))
                    colors.Add(color);
            }
            // Arcane-Edit-End

            if (colors.Count > 0)
                customization.HairGradientColors = colors;
            customization.HairGradientStyle = data.Style;
            customization.HairGradientOffset = data.Offset;
            if (data.WingTipColor is { } tip && Color.TryFromHex(tip, out var colorTip))
            {
                customization.WingTipsEnabled = data.WingTipsEnabled;
                customization.WingTipColor = colorTip.WithAlpha(1f);
            }
        }
        catch (JsonException)
        {
            customization.HairGradientEnabled = false;
        }

        return customization;
    }
}
