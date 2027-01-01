#nullable enable
using Content.Arcane.Server.PdaMessenger;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class PdaMessengerRateLimitTest
{
    [Test]
    public void NormalWindowReservesForwardAndCommentAtomically()
    {
        var history = new List<TimeSpan>();
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.Zero, false, 2), Is.True);
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(0.5), false, 2), Is.True);
        var before = history.ToArray();
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(1), false, 2), Is.False);
        Assert.That(history, Is.EqualTo(before));
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(1), false, 1), Is.True);
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(1.999), false, 1), Is.False);
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(2), false, 2), Is.True);
        Assert.That(history, Has.Count.EqualTo(5));

        // Only two posts at zero expired; the others still occupy their slots.
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(2.499), false, 1), Is.False);
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(2.5), false, 1), Is.True);
        Assert.That(history, Has.Count.EqualTo(5));
    }

    [Test]
    public void PunishmentUsesLastAdmittedPostAcrossModeChanges()
    {
        var history = new List<TimeSpan>();
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.Zero, false, 2), Is.True);
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(9.999), true, 1), Is.False);
        var before = history.ToArray();
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(10), true, 2), Is.False);
        Assert.That(history, Is.EqualTo(before));
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(10), true, 1), Is.True);
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(19.999), true, 1), Is.False);
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(20), true, 1), Is.True);
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(20.5), false, 2), Is.True);
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(30.499), true, 1), Is.False);
        Assert.That(PdaMessengerCartridgeSystem.TryRecordMessagePosts(history, TimeSpan.FromSeconds(30.5), true, 1), Is.True);
        Assert.That(history, Has.Count.EqualTo(5));
    }
}
