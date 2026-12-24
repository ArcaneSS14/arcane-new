#nullable enable
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Notes;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Shared._Arcane.Administration;
using Content.Shared.Administration;
using Content.Shared.Administration.Components;
using Content.Shared.CombatMode;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Database;
using Content.Shared.Interaction.Events;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Weapons.Melee;
using Robust.Client.UserInterface;
using Robust.Server.Console;
using Robust.Shared.Console;
using Robust.Shared.Player;
using Robust.Shared.Utility;
using Ban = Content.Shared.Administration.Ban;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    [Test]
    public async Task InactiveToggleWeaponCannotBePickedUpOrUsedFromHand()
    {
        await CreateBan(BanType.HardPacifism);
        await Server.WaitAssertion(() =>
        {
            var sword = SpawnOnMap("EnergySword");
            Assert.That(SComp<MeleeWeaponComponent>(sword).Damage.GetTotal().Float(), Is.LessThan(10));
            Assert.That(SComp<ItemToggleMeleeWeaponComponent>(sword).ActivatedDamage!.GetTotal().Float(), Is.GreaterThanOrEqualTo(10));
            Assert.That(Hands.TryPickup(_body, sword), Is.False);
            Assert.That(Hands.TryPickup(_body, sword, checkActionBlocker: false), Is.True);
            foreach (var target in new EntityUid?[] { null, SpawnOnMap("Paper"), _body })
            {
                var interaction = new InteractionAttemptEvent(_body, target);
                SEntMan.EventBus.RaiseLocalEvent(_body, ref interaction);
                Assert.That(interaction.Cancelled, Is.True);
            }
            var pulling = new InteractionAttemptEvent(_body, SpawnOnMap("MobHuman")) { IsPulling = true };
            SEntMan.EventBus.RaiseLocalEvent(_body, ref pulling);
            Assert.That(pulling.Cancelled, Is.False);
            Assert.That(Hands.TryDrop(_body, sword), Is.True);
        });
    }

    [Test]
    public async Task BanPanelPardonsOnlySelectedPunishmentsAndKeepsHistory()
    {
        var ban = await CreateBan(BanType.HardPacifism);
        var db = Server.Resolve<IServerDbManager>();
        var serverBan = await db.AddBanAsync(new BanDef(null, BanType.Server, [ServerSession!.UserId], [], [],
            DateTimeOffset.UtcNow, null, [], TimeSpan.Zero, "Unrelated server ban", NoteSeverity.Minor, null, null));
        BanPanelEui panel = null!;
        await Server.WaitPost(() =>
        {
            Server.Resolve<IAdminManager>().PromoteHost(ServerSession!);
            panel = new BanPanelEui();
            Server.Resolve<EuiManager>().OpenEui(panel, ServerSession!);
            panel.ChangePlayer(ServerSession!.UserId, ServerSession.Name, null, null);
        });
        try
        {
            await WaitForPunishmentRows(panel, 1);
            await Server.WaitAssertion(() =>
            {
                var row = ((BanPanelEuiState) panel.GetNewState()).ActivePunishments.Single();
                Assert.That(row.Id, Is.EqualTo(ban.Id));
                Assert.That(row.Type, Is.EqualTo(BanType.HardPacifism));
                Assert.That(row.Reason, Is.EqualTo(ban.Reason));
                Assert.That(row.Addresses, Is.Empty);
                Assert.That(row.HWIds, Is.Empty);
                panel.HandleMessage(new BanPanelEuiStateMsg.PardonPunishmentRequest(serverBan.Id!.Value));
            });
            await Pair.RunTicksSync(3);
            Assert.That((await db.GetBanAsync(serverBan.Id!.Value))!.Unban, Is.Null);
            await Server.WaitPost(() =>
            {
                Server.Resolve<IAdminManager>().DeAdmin(ServerSession!);
                panel.HandleMessage(new BanPanelEuiStateMsg.PardonPunishmentRequest(ban.Id!.Value));
            });
            await Pair.RunTicksSync(3);
            Assert.That((await db.GetBanAsync(ban.Id!.Value))!.Unban, Is.Null, "Removing a punishment requires the Ban permission.");
            await Server.WaitPost(() => Server.Resolve<IAdminManager>().ReAdmin(ServerSession!));
            await WaitForPunishmentRows(panel, 1);
            await Server.WaitPost(() => panel.HandleMessage(new BanPanelEuiStateMsg.PardonPunishmentRequest(ban.Id!.Value)));
            await WaitForPunishmentRows(panel, 0);
            await Server.WaitAssertion(() =>
            {
                Assert.That(panel.IsShutDown, Is.False);
                Assert.That(Bans.IsHardPacifismBanned(ServerSession!), Is.False);
                Assert.That(SHasComp<PunishmentRestrictionComponent>(_body), Is.False);
            });
            var history = await db.GetPunishmentBansAsync(null, ServerSession!.UserId, null, null, includeUnbanned: true);
            Assert.That(history.Single().Id, Is.EqualTo(ban.Id));
            Assert.That(history.Single().Unban, Is.Not.Null);
        }
        finally
        {
            await Server.WaitPost(() => panel.Close());
        }
    }

    [Test]
    public async Task BanPanelIncludesAllModernHwidsAndRejectsPunishmentWithRoles()
    {
        var db = Server.Resolve<IServerDbManager>();
        ImmutableArray<ImmutableArray<byte>> modern = [[11, 12, 13], [21, 22, 23]];
        BanPanelEui panel = null!;
        await Server.WaitPost(() =>
        {
            Server.Resolve<IAdminManager>().PromoteHost(ServerSession!);
            panel = new BanPanelEui();
            Server.Resolve<EuiManager>().OpenEui(panel, ServerSession!);
            panel.ChangePlayer(ServerSession!.UserId, ServerSession.Name, null, null, modern);
        });
        var invalid = new Ban(ServerSession!.Name, null, false, null, true, 60,
            "Invalid mixed punishment", NoteSeverity.Minor, [PassengerJob], null, false) { Type = BanType.DClass };
        await Server.WaitPost(() => panel.HandleMessage(new BanPanelEuiStateMsg.CreateBanRequest(invalid)));
        await Pair.RunTicksSync(3);
        Assert.That(await db.GetPunishmentBansAsync(null, ServerSession.UserId, null, null), Is.Empty);
        var valid = new Ban(ServerSession.Name, null, false, null, true, 60,
            "Panel modern HWIDs", NoteSeverity.Minor, null, null, false)
        {
            Type = BanType.DClass,
            WebhookReason = "Panel public reason",
        };
        BanDef? created = null;
        void Created(BanDef value) => created = value;
        var manager = (BanManager) Bans;
        await Server.WaitPost(() =>
        {
            manager.OnBanCreated += Created;
            panel.HandleMessage(new BanPanelEuiStateMsg.CreateBanRequest(valid));
        });
        try
        {
            for (var tick = 0; tick < 200 && !panel.IsShutDown; tick++)
                await Pair.RunTicksSync(1);
            Assert.That(panel.IsShutDown, Is.True);
            Assert.That(created, Is.Not.Null);
            Assert.That(created!.WebhookReason, Is.EqualTo("Panel public reason"));
            Assert.That(created.HWIds.Select(h => h.ToString()), Is.EquivalentTo(modern.Select(h => new ImmutableTypedHwid(h, HwidType.Modern).ToString())));
            await Pardon(created);
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                manager.OnBanCreated -= Created;
                if (!panel.IsShutDown)
                    panel.Close();
            });
        }
    }

    [Test]
    public async Task GrantCommandReturnsUnifiedIdPublicReasonAndModernHwidInBanlist()
    {
        var user = new NetUserId(Guid.NewGuid());
        var hwid = new ImmutableTypedHwid([31, 32, 33], HwidType.Modern);
        var db = Server.Resolve<IServerDbManager>();
        await db.UpdatePlayerRecordAsync(user, "OfflinePunishmentCommandPlayer", IPAddress.Parse("2001:db8:338::14"), hwid);
        var host = Server.Resolve<IServerConsoleHost>();
        var shell = new PunishmentCaptureShell(host, null);
        BanDef? created = null;
        void Created(BanDef value) => created = value;
        var manager = (BanManager) Bans;
        await Server.WaitPost(() =>
        {
            manager.OnBanCreated += Created;
            host.AvailableCommands["dclassban"].Execute(shell, string.Empty,
                ["OfflinePunishmentCommandPlayer", "Private command reason", "60", "minor", "Public command reason"]);
        });
        try
        {
            for (var tick = 0; tick < 200 && shell.Lines.Count == 0; tick++)
                await Pair.RunTicksSync(1);
            Assert.That(created, Is.Not.Null);
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(shell.Lines.Single(), Does.Contain($"#{created!.Id}"));
            Assert.That(created.WebhookReason, Is.EqualTo("Public command reason"));
            Assert.That(created.HWIds.Single().ToString(), Is.EqualTo(hwid.ToString()));
            shell.Lines.Clear();
            await Server.WaitPost(() => host.AvailableCommands["banlist"].Execute(shell, string.Empty, ["OfflinePunishmentCommandPlayer"]));
            for (var tick = 0; tick < 200 && shell.Lines.Count == 0; tick++)
                await Pair.RunTicksSync(1);
            var punishment = created!;
            Assert.That(shell.Lines, Is.EquivalentTo(new[] { $"[DClass #{punishment.Id}] {punishment.Reason}" }));

            // One ordinary role ban matches the offline account and a live session.
            // Verify both the unified command list and the live cache on pardon.
            created = null;
            await Server.WaitPost(() =>
            {
                var info = new CreateRoleBanInfo("Role command regression").AddJob(PassengerJob);
                info.AddUser(user, "OfflinePunishmentCommandPlayer");
                info.AddUser(ServerSession!.UserId, ServerSession.Name);
                info.WithMinutes(60);
                Bans.CreateRoleBan(info);
            });
            for (var tick = 0; tick < 200 && created == null; tick++)
                await Pair.RunTicksSync(1);
            Assert.That(created, Is.Not.Null);
            var role = created!;
            Assert.That(role.Type, Is.EqualTo(BanType.Role));
            Assert.That(role.Id, Is.Not.Null);
            Assert.That(role.Id, Is.Not.EqualTo(punishment.Id));
            await Server.WaitAssertion(() => Assert.That(JobBanned(PassengerJob.Id), Is.True));

            shell.Lines.Clear();
            await Server.WaitPost(() => host.AvailableCommands["banlist"].Execute(shell, string.Empty, ["OfflinePunishmentCommandPlayer"]));
            for (var tick = 0; tick < 200 && shell.Lines.Count == 0; tick++)
                await Pair.RunTicksSync(1);
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(shell.Lines, Is.EquivalentTo(new[] { $"[DClass #{punishment.Id}] {punishment.Reason}", $"[Role #{role.Id}] {role.Reason}" }));

            await Server.WaitPost(() => host.ExecuteCommand($"pardon {punishment.Id}"));
            await Pair.RunTicksSync(5);
            Assert.That((await db.GetBanAsync(punishment.Id!.Value))!.Unban, Is.Not.Null);
            await Server.WaitAssertion(() => Assert.That(JobBanned(PassengerJob.Id), Is.True));
            shell.Lines.Clear();
            await Server.WaitPost(() => host.AvailableCommands["banlist"].Execute(shell, string.Empty, ["OfflinePunishmentCommandPlayer"]));
            for (var tick = 0; tick < 200 && shell.Lines.Count == 0; tick++)
                await Pair.RunTicksSync(1);
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(shell.Lines, Is.EquivalentTo(new[] { $"[Role #{role.Id}] {role.Reason}" }));

            await Server.WaitPost(() => host.ExecuteCommand($"pardon {role.Id}"));
            await Pair.RunTicksSync(5);
            Assert.That((await db.GetBanAsync(role.Id!.Value))!.Unban, Is.Not.Null);
            await Server.WaitAssertion(() => Assert.That(JobBanned(PassengerJob.Id), Is.False));
        }
        finally
        {
            await Server.WaitPost(() => manager.OnBanCreated -= Created);
        }
    }

    [Test]
    public async Task UnknownBanTypesRemainReadableAndRoutedToBanHistory()
    {
        var db = Server.Resolve<IServerDbManager>();
        var unknown = new BanDef(null, (BanType) 99, [ServerSession!.UserId], [], [], DateTimeOffset.UtcNow,
            null, [], TimeSpan.Zero, "Future ban history", NoteSeverity.Minor, null, null);
        var stored = await db.AddBanAsync(unknown);
        var restored = await db.GetBanAsync(stored.Id!.Value);
        var record = await db.GetBanAsNoteAsync(stored.Id.Value);
        Content.Shared.Administration.Notes.SharedAdminNote? shared = null;
        await Server.WaitAssertion(() =>
        {
            Assert.That(restored!.Type, Is.EqualTo((BanType) 99));
            shared = record!.ToShared();
            Assert.That(shared.NoteType, Is.EqualTo(NoteType.ServerBan), "Unknown ban IDs must stay routed to the ban table.");
            Assert.That(shared.UnknownBanType, Is.EqualTo(99));
            Assert.That(shared.Message, Is.EqualTo(unknown.Reason), "Display metadata must not become part of the editable message.");
        });
        await Client.WaitAssertion(() =>
        {
            var editor = new Content.Client.Administration.UI.Notes.NoteEdit(shared, "UnknownBanTestPlayer", true, true, true);
            editor.OpenCentered();
            try
            {
                Assert.That(Rope.Collapse(editor.FindControl<Robust.Client.UserInterface.Controls.TextEdit>("NoteTextEdit").TextRope),
                    Is.EqualTo(unknown.Reason));
            }
            finally
            {
                editor.Close();
            }
        });
    }

    [Test]
    public async Task ExpirationSendsOneNoticeAndExpiredPardonIsSilent()
    {
        var ban = await CreateBan(BanType.Pacifism, minutes: 1);
        await Pair.RunUntilSynced();
        var received = new List<string>();
        Content.Client.UserInterface.Systems.Chat.ChatUIController chat = null!;
        void Message(Content.Shared.Chat.ChatMessage message) => received.Add(message.Message);
        await Client.WaitPost(() =>
        {
            chat = Client.Resolve<IUserInterfaceManager>().GetUIController<ChatUIController>();
            chat.MessageAdded += Message;
        });
        try
        {
            await Server.WaitPost(() =>
            {
                Bans.ExpirePunishmentBans(ban.ExpirationTime!.Value);
                Bans.ExpirePunishmentBans(ban.ExpirationTime.Value.AddSeconds(1));
            });
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() => Assert.That(received.Count(text => text.Contains($"#{ban.Id}")), Is.EqualTo(1)));
            var count = received.Count;
            await Pardon(ban);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() => Assert.That(received.Count, Is.EqualTo(count)));
            Assert.That((await Server.Resolve<IServerDbManager>().GetBanAsync(ban.Id!.Value))!.Unban, Is.Not.Null);
        }
        finally
        {
            await Client.WaitPost(() => chat.MessageAdded -= Message);
        }
    }

    private async Task WaitForPunishmentRows(BanPanelEui panel, int count)
    {
        var actual = -1;
        for (var tick = 0; tick < 200; tick++)
        {
            await Pair.RunTicksSync(1);
            await Server.WaitPost(() =>
            {
                var state = (BanPanelEuiState) panel.GetNewState();
                actual = state.RestrictionsStatus == PunishmentListStatus.Ready ? state.ActivePunishments.Count : -1;
            });
            if (actual == count)
                return;
        }
        Assert.That(actual, Is.EqualTo(count));
    }

    private sealed class PunishmentCaptureShell(IConsoleHost host, ICommonSession? player) : IConsoleShell
    {
        public readonly List<string> Lines = [];
        public readonly List<string> Errors = [];
        public IConsoleHost ConsoleHost => host;
        public bool IsServer => true;
        public ICommonSession? Player => player;
        public bool IsLocal => player == null;
        public void ExecuteCommand(string command) => host.ExecuteCommand(player, command);
        public void RemoteExecuteCommand(string command) => host.RemoteExecuteCommand(player, command);
        public void WriteLine(string text) => Lines.Add(text);
        public void WriteLine(FormattedMessage message) => Lines.Add(message.ToString());
        public void WriteError(string text) => Errors.Add(text);
        public void Clear() => Lines.Clear();
    }
}
