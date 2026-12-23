#nullable enable
using System.Globalization;
using System.Linq;
using System.Net;
using Content.Arcane.Server.Discord;
using Content.IntegrationTests.Fixtures;
using Content.Server.Database;
using Content.Server.Discord;
using Content.Shared.Database;
using Content.Trauma.Common.CCVar;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    [Test]
    public async Task WebhookResolvesOfflineNamesFiltersAndBoundsQuotedPayloads()
    {
        await OverrideCVar(Side.Server, TraumaCVars.GamerWordsRegex, "^HiddenWebhookTestName$");
        Assert.DoesNotThrow(() => BanWebhookSystem.GetBanLocalizationKeys((BanType) 99));
        var db = Server.Resolve<IServerDbManager>();
        var user = new NetUserId(Guid.NewGuid());
        var hidden = new NetUserId(Guid.NewGuid());
        var admin = new NetUserId(Guid.NewGuid());
        await db.UpdatePlayerRecordAsync(user, "Offline`Player\r\nname", IPAddress.Loopback, null);
        await db.UpdatePlayerRecordAsync(hidden, "HiddenWebhookTestName", IPAddress.Loopback, null);
        await db.UpdatePlayerRecordAsync(admin, "Offline`Admin\rname", IPAddress.Loopback, null);
        var ban = new BanDef(123, BanType.HardPacifism, [user, hidden], [], [], DateTimeOffset.UtcNow,
            null, [9876], TimeSpan.Zero, "private", NoteSeverity.Minor, admin, null)
            .WithWebhookReason(string.Concat(Enumerable.Repeat("`[link](https://example.invalid)\r\n# fake heading\rfake field\n", 200)));
        var loc = Server.Resolve<ILocalizationManager>();
        var previous = loc.DefaultCulture!;
        try
        {
            foreach (var culture in new[] { "en-US", "ru-RU" })
            {
                WebhookPayload? payload = null;
                await RunServerTask(async () =>
                {
                    loc.SetCulture(CultureInfo.GetCultureInfo(culture));
                    payload = await SEntMan.System<BanWebhookSystem>().CreatePayloadAsync(ban);
                });
                var embed = payload!.Value.Embeds!.Single();
                Assert.That(embed.Description, Does.Contain("Offline'Player name"));
                Assert.That(embed.Description, Does.Contain("Offline'Admin name"));
                Assert.That(embed.Description, Does.Not.Contain("HiddenWebhookTestName").And.Not.Contain("``").And.Not.Contain('\r'));
                Assert.That(embed.Description, Does.Contain(loc.GetString("ban-webhook-redacted")));
                Assert.That(embed.Description, Does.Contain("`\n> `# fake heading"));
                Assert.That(embed.Description!.Length, Is.LessThanOrEqualTo(4096));
                Assert.That(embed.Description.Count(c => c == '`') % 2, Is.Zero, "Truncation must leave code spans closed.");
                Assert.That(embed.Description, Does.Contain('…'));
                Assert.That(embed.Title, Does.Contain("#123"));
                Assert.That(embed.Title!.Length, Is.LessThanOrEqualTo(256));
                Assert.That(embed.Footer!.Value.Text, Does.Contain("9876").And.Contain("#123"));
                Assert.That(embed.Footer.Value.Text.Length, Is.LessThanOrEqualTo(2048));
                Assert.That(payload.Value.Username!.Length, Is.LessThanOrEqualTo(80));
            }
        }
        finally
        {
            await Server.WaitPost(() => loc.SetCulture(previous));
        }
    }

}
