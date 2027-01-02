#nullable enable

using Content.Arcane.Server.GameRules.SecretPlus;
using Content.Server.GameTicking;
using Content.Server.Voting.Managers;

namespace Content.IntegrationTests.Tests._Arcane.GameRules;

[TestFixture]
public sealed class ReserveAndLobbyPolicyTest
{
    [Test]
    public void RerunsOnlyCreditLosersOfTheFinalBallotThatActuallyPlayed()
    {
        var weights = new VoteManager.LobbyVoteWeights();
        string[] ids = ["TheGhost", "SecretPlusLow", "Secret"];
        weights.Stage(1, ids[0], weights.Score(ids, [14, 8, 3]));
        weights.Stage(1, ids[1], weights.Score(ids, [7, 9, 2]));
        weights.CommitPlayed(1, ids[1]);
        weights.CommitPlayed(1, ids[1]);
        Assert.That(new[] { weights.Get(ids[0]), weights.Get(ids[1]), weights.Get(ids[2]) }, Is.EqualTo(new long[] { 7, 0, 2 }));

        string[] eligible = [ids[0], ids[1]];
        weights.Stage(2, ids[0], weights.Score(eligible, [1, 2]));
        weights.CommitPlayed(3, ids[0]); // aborted generation
        weights.Stage(4, ids[0], weights.Score(eligible, [1, 2]));
        weights.CommitPlayed(4, ids[1]); // fallback rather than winner
        Assert.That(weights.Get(ids[0]), Is.EqualTo(7));
        weights.Stage(5, ids[0], weights.Score(eligible, [1, 2]));
        weights.CommitPlayed(5, ids[0]);
        Assert.That(new[] { weights.Get(ids[0]), weights.Get(ids[1]), weights.Get(ids[2]) }, Is.EqualTo(new long[] { 0, 2, 2 }));
    }

    [Test]
    public void PlayedHistoryGatesTheWholeModeFamily()
    {
        string[] modes = ["TheGhost", "SecretPlusLow", "SecretPlusMid", "Secret", "SecretPlusHigh"];
        (string? Last, int Count, bool[] Allowed)[] cases =
        [
            (null, 0, [true, true, true, true, false]),
            ("TheGhost", 1, [true, true, true, true, false]),
            ("TheGhost", 2, [false, true, true, true, true]),
            ("SecretPlusLow", 2, [true, false, true, true, false]),
            ("SecretPlusMid", 1, [true, true, false, false, false]),
            ("Secret", 1, [true, true, false, false, false]),
            ("SecretPlusHigh", 1, [true, true, true, true, false]),
        ];
        foreach (var (last, count, allowed) in cases)
        {
            for (var i = 0; i < modes.Length; i++)
                Assert.That(ServerGameTicker.AllowedByPlayedHistory(modes[i], last, count), Is.EqualTo(allowed[i]), $"{last}/{count}: {modes[i]}");
        }
    }

    [Test]
    public void BothSignsOfPassiveChangeSplitWithoutCreatingPointsAtZero()
    {
        var budget = new SecretPlusComponent();
        SecretPlusSystem.ApplyPassiveDelta(budget, -12.5f);
        Assert.That(budget.ChaosScore, Is.EqualTo(-6.25f));
        Assert.That(budget.SecurityReserve, Is.EqualTo(6.25f));
        SecretPlusSystem.ApplyPassiveDelta(budget, 20.5f);
        Assert.That(budget.ChaosScore, Is.EqualTo(4f));
        Assert.That(budget.SecurityReserve, Is.EqualTo(-4f));
        SecretPlusSystem.ApplyPassiveDelta(budget, -8f);
        Assert.That(budget.ChaosScore, Is.Zero);
        Assert.That(budget.SecurityReserve, Is.Zero);
    }
}
