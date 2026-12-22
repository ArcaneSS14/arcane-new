using System.Collections.Concurrent;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Content.Arcane.Common.CCVar;
using Content.Goobstation.Common.CCVar;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.CCVar;
using Robust.Shared;
using Robust.Shared.Network;

namespace Content.Server.Connection;

public sealed partial class ConnectionManager
{
    private const string DiscordLinkRequiredKey = "discord_link_required";
    private const string DiscordLinkCodeKey = "discord_link_code";
    private const string DiscordInviteLinkKey = "discord_invite_link";

    private static readonly TimeSpan DiscordLinkCodeCacheDuration = TimeSpan.FromMinutes(1);
    private const int MaxDiscordLinkCodeCacheEntries = 512;

    private readonly ConcurrentDictionary<NetUserId, (Guid Code, TimeSpan ExpiresAt)> _discordLinkCodeCache = new();

    /// <summary>
    /// Rejects connecting players without a linked Discord account when <see cref="GoobCVars.RMCDiscordAccountLinkRequired"/> is enabled.
    /// </summary>
    internal async Task<(ConnectionDenyReason, string, List<BanDef>?, Dictionary<string, object>?)?> CheckDiscordLinkAsync(
        NetConnectingArgs e,
        Admin? adminData,
        CancellationToken cancel = default)
    {
        if (!_cfg.GetCVar(GoobCVars.RMCDiscordAccountLinkRequired))
            return null;

        // Allow unauthenticated local/dev and integration test connections while enforcing on live auth servers.
        if (e.AuthType != LoginType.LoggedIn &&
            (e.UserData.IsLocal || IPAddress.IsLoopback(e.IP.Address) || _cfg.GetCVar(CVars.AuthMode) == (int) AuthMode.Disabled))
            return null;

        if (adminData != null && _cfg.GetCVar(ArcaneCVars.DiscordRequireLinkAdminBypass))
            return null;

        if (_cfg.GetCVar(ArcaneCVars.DiscordRequireLinkWhitelistBypass) && await _db.GetWhitelistStatusAsync(e.UserId))
            return null;

        if (await _db.HasLinkedAccount(e.UserId.UserId, cancel))
            return null;

        var inviteLink = _cfg.GetCVar(GoobCVars.RMCDiscordAccountLinkingMessageLink);
        if (string.IsNullOrWhiteSpace(inviteLink))
            inviteLink = _cfg.GetCVar(CCVars.InfoLinksDiscord);

        var properties = new Dictionary<string, object>
        {
            [DiscordLinkRequiredKey] = true,
        };

        if (!string.IsNullOrWhiteSpace(inviteLink))
            properties[DiscordInviteLinkKey] = inviteLink;

        if (!ServerPreferencesManager.ShouldStorePrefs(e.AuthType))
        {
            return (ConnectionDenyReason.Whitelist, _loc.GetString("discord-link-required-auth-required"), null, properties);
        }

        var codeText = (await GetOrCreateDiscordLinkCodeAsync(e)).ToString();
        properties[DiscordLinkCodeKey] = codeText;

        var reason = _loc.GetString(
            "rmc-ui-discord-link-required-with-code",
            ("code", codeText),
            ("command", $"/link code:{codeText}"));

        if (!string.IsNullOrWhiteSpace(inviteLink))
            reason += "\n" + _loc.GetString("rmc-ui-discord-invite-link", ("invite", inviteLink));

        return (ConnectionDenyReason.Whitelist, reason, null, properties);
    }

    private async Task<Guid> GetOrCreateDiscordLinkCodeAsync(NetConnectingArgs e)
    {
        var now = _gameTiming.RealTime;
        if (_discordLinkCodeCache.TryGetValue(e.UserId, out var cached) && cached.ExpiresAt > now)
            return cached.Code;

        // RMCLinkingCodes has a foreign key to Player.UserId, so first-time connectors need a Player row first.
        await _db.UpdatePlayerRecordAsync(e.UserId, e.UserName, e.IP.Address, e.UserData.GetModernHwid());
        var code = await _db.GetLinkingCode(e.UserId.UserId) ?? Guid.NewGuid();
        await _db.SetLinkingCode(e.UserId.UserId, code);

        if (_discordLinkCodeCache.Count >= MaxDiscordLinkCodeCacheEntries)
            _discordLinkCodeCache.Clear();

        _discordLinkCodeCache[e.UserId] = (code, now + DiscordLinkCodeCacheDuration);
        return code;
    }
}
