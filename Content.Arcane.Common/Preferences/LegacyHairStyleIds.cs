using System;
using System.Collections.Generic;
using System.Linq;

namespace Content.Arcane.Common.Preferences;

/// <summary>
/// IDs for old scalar hair and equivalent new markings with identical sprites.
/// Keep the old ID in the shared scalar and the new ID in the organ projection.
/// </summary>
public static class LegacyHairStyleIds
{
    private static readonly Dictionary<string, string> LegacyToCurrent = new(StringComparer.Ordinal)
    {
        ["HumanHairCotton"] = "cotton",
        ["HumanHairGloomyLonger"] = "gloomy_longer",
        ["HumanHairImpish"] = "impish",
        ["HumanHairLila"] = "lila",
        ["HumanHairLongTails"] = "longdtails",
        ["HumanHairMermaid"] = "mermaid",
        ["HumanHairShy"] = "shy",
        ["HumanHairStrictLong"] = "strict_long",
        ["HumanHairTwinTail"] = "twintail",
    };

    private static readonly Dictionary<string, string> CurrentToLegacy =
        LegacyToCurrent.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    public static string ToCurrent(string? id) => id == null ? string.Empty : LegacyToCurrent.GetValueOrDefault(id, id);
    public static string ToLegacy(string id) => CurrentToLegacy.GetValueOrDefault(id, id);
}
