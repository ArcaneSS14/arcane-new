using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using Content.Arcane.Common.CCVar;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.Discord;
using Content.Server.GameTicking;
using Content.Shared._Arcane.Administration;
using Content.Shared.Database;
using Robust.Server;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Discord;

/// <summary>
/// Posts server, role, and punishment bans to the Discord webhook in discord.ban_webhook.
/// </summary>
public sealed partial class BanWebhookSystem : EntitySystem
{
    private const int TitleLimit = 256;
    private const int DescriptionLimit = 4096;
    private const int FooterLimit = 2048;
    private const int UsernameLimit = 80;
    private const int NameCacheLimit = 256;

    private static readonly Dictionary<NoteSeverity, int> SeverityColors = new()
    {
        { NoteSeverity.High, 12198144 },
        { NoteSeverity.Medium, 12207872 },
        { NoteSeverity.Minor, 14072832 },
        { NoteSeverity.None, 42198 },
    };

    [Dependency] private IBanManager _bans = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private DiscordWebhook _discord = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IBaseServer _server = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<NetUserId, (string Name, TimeSpan Expires)> _names = [];
    private string _webhookUrl = string.Empty;
    private Task<WebhookIdentifier?>? _identifier;

    public override void Initialize()
    {
        base.Initialize();

        if (_bans is BanManager manager)
            manager.OnBanCreated += OnBanCreated;
        Subs.CVar(_cfg, ArcaneCVars.DiscordBanWebhook, url =>
        {
            _webhookUrl = url;
            _identifier = null;
        }, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        if (_bans is BanManager manager)
            manager.OnBanCreated -= OnBanCreated;
    }

    private void OnBanCreated(BanDef ban)
    {
        if (string.IsNullOrWhiteSpace(_webhookUrl))
            return;

        _ = Send(ban, _webhookUrl);
    }

    /// <summary>
    /// Builds the same public payload used by the sender, without performing a network request.
    /// </summary>
    public async Task<WebhookPayload> CreatePayloadAsync(BanDef ban)
    {
        var empty = Loc.GetString("ban-webhook-empty");
        var players = new List<string>(ban.UserIds.Length);
        foreach (var id in ban.UserIds)
        {
            var name = await ResolveName(id);
            var check = new BanWebhookNameCheckEvent(name);
            RaiseLocalEvent(ref check);
            players.Add(check.Allowed ? name : Loc.GetString("ban-webhook-redacted"));
        }
        var player = Limit(SingleLine(players.Count == 0 ? empty : string.Join(", ", players)), TitleLimit);
        var admin = Limit(SingleLine(ban.BanningAdmin is { } adminId ? await ResolveName(adminId) : empty), TitleLimit);
        var expiration = ban.ExpirationTime is { } expires
            ? $"<t:{expires.ToUnixTimeSeconds()}:f>"
            : Loc.GetString("ban-webhook-empty-expiration");
        var roles = ban.Type == BanType.Role && ban.Roles is { } roleDefs
            ? Limit(string.Join('\n', roleDefs.Select(role => $"> - `{SingleLine(role.RoleId)}`")), DescriptionLimit / 4)
            : string.Empty;

        var (titleKey, descriptionKey) = GetBanLocalizationKeys(ban.Type);
        string Description(string reason) => Loc.GetString(descriptionKey,
            ("player", player), ("admin", admin), ("expiration", expiration), ("severity", ban.Severity),
            ("reason", reason), ("roles", roles));
        var rawReason = string.IsNullOrWhiteSpace(ban.WebhookReason) ? ban.Reason : ban.WebhookReason;
        // Budget the escaped reason before interpolation, so truncation cannot split its quote/code delimiters.
        var reason = QuoteReason(rawReason, Math.Max(0, DescriptionLimit - Description(string.Empty).Length));
        var idSuffix = ban.Id is { } banId ? $" | #{banId}" : string.Empty;
        var round = ban.RoundIds.IsDefaultOrEmpty ? _ticker.RoundId : ban.RoundIds.Max();

        return new WebhookPayload
        {
            Username = Limit(SingleLine(Loc.GetString("server-ban-webhook-name")), UsernameLimit),
            Embeds = new List<WebhookEmbed>
            {
                new()
                {
                    Title = Limit(Loc.GetString(titleKey) + idSuffix, TitleLimit),
                    Color = SeverityColors.GetValueOrDefault(ban.Severity, 42198),
                    Description = Description(reason),
                    Footer = new WebhookEmbedFooter
                    {
                        Text = Limit(Loc.GetString("ban-webhook-footer",
                            ("serverName", Limit(SingleLine(_server.ServerName), FooterLimit / 2)), ("roundId", round)) + idSuffix, FooterLimit),
                    },
                },
            },
        };
    }

    private async Task<string> ResolveName(NetUserId id)
    {
        if (_names.TryGetValue(id, out var cached) && cached.Expires > _timing.RealTime)
            return cached.Name;

        var name = (await _db.GetPlayerRecordByUserId(id))?.LastSeenUserName
            ?? (_players.TryGetPlayerData(id, out var data) ? data.UserName : id.ToString());
        if (_names.Count >= NameCacheLimit)
            _names.Clear();
        _names[id] = (name, _timing.RealTime + TimeSpan.FromMinutes(5));
        return name;
    }

    private async Task<WebhookIdentifier?> ResolveWebhook(string url)
    {
        return (await _discord.GetWebhook(url))?.ToIdentifier();
    }

    private async Task Send(BanDef ban, string url)
    {
        try
        {
            var payload = await CreatePayloadAsync(ban);
            if (url != _webhookUrl)
                return;

            var request = _identifier ??= ResolveWebhook(url);
            if (await request is not { } identifier)
            {
                if (_identifier == request)
                    _identifier = null;
                return;
            }
            if (url != _webhookUrl)
                return;

            using var response = await _discord.CreateMessage(identifier, payload);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound && _identifier == request)
                _identifier = null;
        }
        catch (Exception e)
        {
            Log.Error($"Error while sending ban webhook to Discord: {e}");
        }
    }

    private static string Normalize(string value) => value.Replace('`', '\'').Replace("\r\n", "\n").Replace('\r', '\n');

    private static string SingleLine(string value) => Normalize(value).Replace('\n', ' ');

    private static string Limit(string value, int limit)
    {
        if (value.Length <= limit)
            return value;
        var end = limit - 1;
        if (end > 0 && char.IsHighSurrogate(value[end - 1]))
            end--;
        return value[..end] + "…";
    }

    private static string QuoteReason(string value, int budget)
    {
        value = Normalize(value);
        const string lineBreak = "`\n> `";
        var length = value.Length + value.Count(c => c == '\n') * (lineBreak.Length - 1);
        if (length <= budget)
            return value.Replace("\n", lineBreak);
        if (budget == 0)
            return string.Empty;

        var result = new StringBuilder(budget);
        for (var index = 0; index < value.Length; index++)
        {
            var size = char.IsHighSurrogate(value[index]) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]) ? 2 : 1;
            var fragment = value[index] == '\n' ? lineBreak : value.Substring(index, size);
            if (result.Length + fragment.Length >= budget)
                break;
            result.Append(fragment);
            index += size - 1;
        }
        return result.Append('…').ToString();
    }

    /// <summary>
    /// Selects the webhook localization contract for each stored ban type.
    /// </summary>
    public static (string Title, string Description) GetBanLocalizationKeys(BanType type)
    {
        return type switch
        {
            BanType.Server => ("server-ban-webhook-title", "server-ban-webhook-description"),
            BanType.Role => ("role-ban-webhook-title", "role-ban-webhook-description"),
            BanType.DClass => ("dclass-ban-webhook-title", "dclass-ban-webhook-description"),
            BanType.Pacifism => ("pacifism-ban-webhook-title", "pacifism-ban-webhook-description"),
            BanType.HardPacifism => ("hard-pacifism-ban-webhook-title", "hard-pacifism-ban-webhook-description"),
            _ => ("unknown-ban-webhook-title", "server-ban-webhook-description"),
        };
    }
}
