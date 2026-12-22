using Robust.Shared.Network;

namespace Content.Client._Arcane.LinkAccount;

public readonly record struct DiscordAuthConnectionDenyInfo(
    bool LinkRequired,
    bool PlayerRoleRequired,
    string? Code,
    string? InviteLink)
{
    public bool Visible => LinkRequired || PlayerRoleRequired || !string.IsNullOrEmpty(Code);
}

public static class DiscordAuthConnectionDeny
{
    private const string DiscordLinkRequiredKey = "discord_link_required";
    private const string DiscordPlayerRoleRequiredKey = "discord_player_role_required";
    private const string DiscordLinkCodeKey = "discord_link_code";
    private const string DiscordInviteLinkKey = "discord_invite_link";

    public static DiscordAuthConnectionDenyInfo FromReason(INetStructuredReason? reason, string? fallbackReason = null)
    {
        var linkRequired = reason?.Message.BoolOf(DiscordLinkRequiredKey, false) == true;
        var playerRoleRequired = reason?.Message.BoolOf(DiscordPlayerRoleRequiredKey, false) == true;
        var structuredAuthDeny = linkRequired || playerRoleRequired;

        var code = structuredAuthDeny ? reason?.Message.StringOf(DiscordLinkCodeKey) : null;
        var inviteLink = structuredAuthDeny ? NormalizeHttpUri(reason?.Message.StringOf(DiscordInviteLinkKey)) : null;

        fallbackReason ??= reason?.Reason;
        var fallbackIsDiscordLink = structuredAuthDeny || IsDiscordLinkFallbackReason(fallbackReason);

        if (fallbackIsDiscordLink)
        {
            if (string.IsNullOrEmpty(code))
                code = ExtractCode(fallbackReason);

            if (string.IsNullOrEmpty(inviteLink))
                inviteLink = ExtractInviteLink(fallbackReason);
        }

        return new DiscordAuthConnectionDenyInfo(
            linkRequired,
            playerRoleRequired,
            code,
            inviteLink);
    }

    public static string? NormalizeHttpUri(string? rawUri)
    {
        if (string.IsNullOrWhiteSpace(rawUri))
            return null;

        var trimmed = rawUri.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return null;

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return null;

        return uri.AbsoluteUri;
    }

    private static bool IsDiscordLinkFallbackReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return false;

        return reason.Contains("/link", StringComparison.OrdinalIgnoreCase)
               || reason.Contains("Link code:", StringComparison.OrdinalIgnoreCase)
               || reason.Contains("Код привязки:", StringComparison.OrdinalIgnoreCase)
               || reason.Contains("Link your Discord", StringComparison.OrdinalIgnoreCase)
               || reason.Contains("Привяжите Discord", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractCode(string? reason)
    {
        if (string.IsNullOrEmpty(reason))
            return null;

        var parts = reason.Split(
            [' ', '\r', '\n', '\t', ':', ';', ',', '.', '(', ')', '[', ']', '{', '}', '"', '\''],
            StringSplitOptions.RemoveEmptyEntries);

        foreach (var part in parts)
        {
            if (Guid.TryParse(part, out var code))
                return code.ToString();
        }

        return null;
    }

    private static string? ExtractInviteLink(string? reason)
    {
        if (string.IsNullOrEmpty(reason))
            return null;

        var parts = reason.Split(
            [' ', '\r', '\n', '\t', '<', '>', '"', '\''],
            StringSplitOptions.RemoveEmptyEntries);

        foreach (var part in parts)
        {
            var link = part.TrimEnd('.', ',', ';', ')', ']');
            if (link.StartsWith("https://discord.gg/", StringComparison.OrdinalIgnoreCase)
                || link.StartsWith("http://discord.gg/", StringComparison.OrdinalIgnoreCase)
                || link.StartsWith("https://discord.com/invite/", StringComparison.OrdinalIgnoreCase)
                || link.StartsWith("http://discord.com/invite/", StringComparison.OrdinalIgnoreCase))
            {
                if (NormalizeHttpUri(link) is { } normalized)
                    return normalized;
            }
        }

        return null;
    }
}
