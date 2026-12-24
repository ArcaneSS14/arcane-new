#nullable enable
using System.Globalization;
using System.Linq;
using System.Net;
using Content.Client.Administration.UI.Notes;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Administration.BanList;
using Content.Shared.Administration.Notes;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using ClientBanPanel = Content.Client.Administration.UI.BanPanel.BanPanel;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    [Test]
    public async Task PunishmentNotesKeepTypePrefixAndCardsUsePermanentWording()
    {
        await Client.WaitAssertion(() =>
        {
            var loc = Client.Resolve<ILocalizationManager>();
            var previous = loc.DefaultCulture!;
            try
            {
                foreach (var culture in new[] { "en-US", "ru-RU" })
                {
                    loc.SetCulture(CultureInfo.GetCultureInfo(culture));
                    var panel = new ClientBanPanel();
                    panel.OpenCentered();
                    try
                    {
                        foreach (var (noteType, banType, suffix) in new[]
                        {
                            (NoteType.DClassBan, BanType.DClass, "dclass"),
                            (NoteType.PacifismBan, BanType.Pacifism, "pacifism"),
                            (NoteType.HardPacifismBan, BanType.HardPacifism, "hard-pacifism"),
                        })
                        {
                            var note = new SharedAdminNote(1, [], [], null, TimeSpan.Zero, noteType,
                                "Formatting regression", NoteSeverity.Minor, false, "Moderator", "Moderator",
                                DateTime.UtcNow, null, null, null, null, null, null);
                            var popup = new AdminNotesLinePopup(note, "Player", false, false);
                            try
                            {
                                Assert.That(popup.FindControl<Label>("TypeLabel").Text,
                                    Is.EqualTo(loc.GetString("admin-notes-type",
                                        ("type", loc.GetString($"admin-notes-type-{suffix}-ban")))), culture);
                            }
                            finally
                            {
                                popup.Close();
                            }

                            panel.UpdateActivePunishments([new SharedBan(1, banType, [], [], [], DateTime.UtcNow,
                                null, note.Message, "Moderator", null, null)]);
                            var description = panel.FindControl<BoxContainer>("PunishmentRows")
                                .Children.OfType<RichTextLabel>().Single().Text;
                            Assert.That(description, Does.Contain(loc.GetString("punishment-ban-expires-permanent"))
                                .And.Not.Contain(loc.GetString("ban-list-permanent")), culture);
                        }
                        if (culture == "en-US")
                            Assert.That(loc.GetString("ban-panel-dclass-hint"), Does.Contain("the player's character"));
                    }
                    finally
                    {
                        panel.Close();
                    }
                }
            }
            finally
            {
                loc.SetCulture(previous);
            }
        });
    }

    [Test]
    public async Task PermanentPunishmentNoticesAndAddressOnlyAlertsHaveReadableTargets()
    {
        var loc = Server.Resolve<ILocalizationManager>();
        var previous = loc.DefaultCulture!;
        var received = new List<string>();
        ChatUIController chat = null!;
        void Message(ChatMessage message) => received.Add(message.Message);
        await Server.WaitPost(() => Server.Resolve<IAdminManager>().PromoteHost(ServerSession!));
        await Pair.RunUntilSynced();
        await Client.WaitPost(() =>
        {
            chat = Client.Resolve<IUserInterfaceManager>().GetUIController<ChatUIController>();
            chat.MessageAdded += Message;
        });
        try
        {
            foreach (var culture in new[] { "en-US", "ru-RU" })
            {
                await Server.WaitPost(() => loc.SetCulture(CultureInfo.GetCultureInfo(culture)));
                var ban = await CreateBan(BanType.Pacifism);
                BanDef addressBan = null!;
                await RunServerTask(async () =>
                {
                    var info = new CreateServerBanInfo("Address-only formatting regression");
                    info.AddAddressRange(IPAddress.Parse("192.0.2.38"), 32);
                    addressBan = await Bans.CreatePacifismBan(info);
                });
                await Pair.RunUntilSynced();
                await Client.WaitAssertion(() =>
                {
                    var permanent = loc.GetString("punishment-ban-expires-permanent");
                    var notice = loc.GetString("punishment-ban-pacifism-active", ("reason", ban.Reason), ("expires", permanent));
                    Assert.That(received.Any(text => text.Contains(notice)), Is.True, culture);
                    var alert = loc.GetString("punishment-ban-admin-alert", ("admin", loc.GetString("system-user")),
                        ("id", addressBan.Id!.Value), ("type", loc.GetString("ban-panel-pacifism")),
                        ("target", loc.GetString("punishment-ban-target-ip-hwid")),
                        ("reason", addressBan.Reason), ("expires", permanent));
                    Assert.That(received.Any(text => text.Contains(alert)), Is.True, culture);
                });
                await Pardon(ban);
                await Pardon(addressBan);
            }
        }
        finally
        {
            await Client.WaitPost(() => chat.MessageAdded -= Message);
            await Server.WaitPost(() => loc.SetCulture(previous));
        }
    }
}
