using System.IO;
using System.Text;
using System.Text.Json;
using Content.Shared.Administration;
using Content.Shared.Chat;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.Administration.UI;

public sealed partial class AdminAnnounceEui
{
    private void DispatchCompactAnnouncement(AdminAnnounceEuiMsg.DoAnnounce request, string text)
    {
        var heading = AnnouncementLine(request.Announcer, ChatAnnouncement.MaxHeadingLength);
        var markup = CompactAnnouncementText.Format(heading, text,
            ValidateColor(request.CompactHeadingColor) ?? Color.Gold,
            ValidateColor(request.CompactBodyColor) ?? Color.White);
        switch (request.AnnounceType)
        {
            case AdminAnnounceType.Station:
                _chatSystem.DispatchCompactGlobalAnnouncement(text, heading, markup);
                break;
            case AdminAnnounceType.Server:
                _chatManager.DispatchServerAnnouncement(null, text, sender: Player, compactMarkup: markup);
                break;
        }
    }

    private static Color? ValidateColor(Color? color) =>
        color is { R: >= 0f and <= 1f, G: >= 0f and <= 1f, B: >= 0f and <= 1f } valid ? valid.WithAlpha(1f) : null;

    [Dependency] private IResourceManager _announceResources = default!;
    [Dependency] private IPrototypeManager _announcePrototypes = default!;

    private static string? AnnouncementLine(string? value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var result = new StringBuilder(limit);
        foreach (var rune in value.Trim().EnumerateRunes())
        {
            if (result.Length + rune.Utf16SequenceLength > limit)
                break;

            if (Rune.IsControl(rune))
                result.Append(' ');
            else
                result.Append(rune.ToString());
        }

        var line = result.ToString().Trim();
        return line.Length == 0 ? null : line;
    }

    private SpriteSpecifier? ValidateAnnouncementThumbnail(SpriteSpecifier? sprite)
    {
        switch (sprite)
        {
            case SpriteSpecifier.EntityPrototype { EntityPrototypeId: { Length: > 0 and <= 160 } id }
                when _announcePrototypes.TryIndex<EntityPrototype>(id, out var prototype) && !prototype.Abstract:
                return sprite;
            case SpriteSpecifier.Texture texture
                when IsAnnouncementTexturePath(texture.TexturePath, "png")
                    && _announceResources.ContentFileExists(texture.TexturePath):
                return sprite;
            case SpriteSpecifier.Rsi rsi
                when IsAnnouncementTexturePath(rsi.RsiPath, "rsi")
                    && rsi.RsiState is { Length: > 0 and <= 128 }
                    && HasAnnouncementState(rsi):
                return sprite;
            default:
                return null;
        }
    }

    private static bool IsAnnouncementTexturePath(ResPath path, string extension)
    {
        return path.CanonPath is { Length: > 10 and <= 512 } value
            && value.StartsWith("/Textures/", StringComparison.Ordinal)
            && !value.Contains('\\') && !value.Contains(':') && !value.Contains('\0')
            && path == path.Clean()
            && path.Extension.Equals(extension, StringComparison.OrdinalIgnoreCase);
    }

    private bool HasAnnouncementState(SpriteSpecifier.Rsi rsi)
    {
        try
        {
            if (!_announceResources.TryContentFileRead(rsi.RsiPath / "meta.json", out var stream))
                return false;

            using (stream)
            using (var meta = JsonDocument.Parse(stream))
            {
                if (meta.RootElement.ValueKind != JsonValueKind.Object
                    || !meta.RootElement.TryGetProperty("states", out var states)
                    || states.ValueKind != JsonValueKind.Array)
                    return false;

                foreach (var state in states.EnumerateArray())
                {
                    if (state.ValueKind == JsonValueKind.Object
                        && state.TryGetProperty("name", out var name)
                        && name.ValueKind == JsonValueKind.String
                        && name.ValueEquals(rsi.RsiState))
                        return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return false;
        }

        return false;
    }
}
