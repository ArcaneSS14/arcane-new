#nullable enable
using System;
using Content.Server.Administration.Notes;
using Content.Server.Database;
using Content.Shared.Administration.Notes;
using Content.Shared.Database;
using NUnit.Framework;
using Robust.Shared.Network;

namespace Content.Tests.Server._Arcane.Administration;

[TestFixture, Parallelizable(ParallelScope.All)]
public sealed class PunishmentBanTest
{
    [Test]
    public void PunishmentAndUnknownBanTypesKeepTheirIdentityInNotes()
    {
        var issued = DateTimeOffset.UnixEpoch;
        var player = new PlayerRecord(new NetUserId(Guid.Parse("11111111-1111-4111-8111-111111111111")),
            issued, "Player", issued, null, null);
        var moderator = player with { LastSeenUserName = "Moderator" };
        foreach (var (type, noteType) in new[]
        {
            (BanType.DClass, NoteType.DClassBan),
            (BanType.Pacifism, NoteType.PacifismBan),
            (BanType.HardPacifism, NoteType.HardPacifismBan),
            ((BanType) 255, NoteType.ServerBan),
        })
        {
            // These persisted types must remain valid without the Role ban's required role list.
            var ban = new BanDef(42, type, [player.UserId], [], [], issued, null, [], TimeSpan.Zero,
                "Original reason", NoteSeverity.Minor, moderator.UserId, null);
            var note = new BanNoteRecord(ban.Id!.Value, ban.Type, [], [player], ban.PlaytimeAtNote,
                ban.Reason, ban.Severity, moderator, ban.BanTime, null, null, ban.ExpirationTime,
                false, moderator, issued.UtcDateTime, []);

            var shared = note.ToShared();
            Assert.That(shared.NoteType, Is.EqualTo(noteType), type.ToString());
            Assert.That(shared.Id, Is.EqualTo(ban.Id));
            Assert.That(shared.Message, Is.EqualTo(ban.Reason), "Display labels must not enter the saved reason.");
            Assert.That(shared.BannedRoles, Is.Null);
            Assert.That(shared.UnbannedTime, Is.EqualTo(issued.UtcDateTime));
            Assert.That(shared.UnknownBanType, Is.EqualTo(type == (BanType) 255 ? 255 : (int?) null));
        }
    }
}
