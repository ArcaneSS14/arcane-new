#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.Voting;
using Content.Server.Voting.Managers;

namespace Content.IntegrationTests.Tests._Arcane.Voting;

[TestOf(typeof(VoteManager))]
public sealed class VoteAuthorityTest : GameTest
{
    [Test]
    public async Task VotesRequireEligibilityAndStableLifecycle()
    {
        await Server.WaitAssertion(() =>
        {
            var votes = Server.ResolveDependency<IVoteManager>();
            var session = ServerSession!;
            var previous = session.AttachedEntity;
            var created = new List<IVoteHandle>();

            IVoteHandle Create(VoteManager.VoterEligibility eligibility, TimeSpan? duration = null)
            {
                var vote = votes.CreateVote(new VoteOptions
                {
                    Title = "Test vote",
                    Options = [("First", 0), ("Second", 1)],
                    VoterEligibility = eligibility,
                    Duration = duration ?? TimeSpan.FromMinutes(1),
                });
                created.Add(vote);
                return vote;
            }

            try
            {
                if (previous != null)
                    Assert.That(Server.PlayerMan.SetAttachedEntity(session, null), Is.True);

                var restricted = Create(VoteManager.VoterEligibility.Ghost);
                Assert.That(restricted.IsEligible(session), Is.False);
                restricted.CastVote(session, 0);
                Assert.That(restricted.CastVotes, Is.Empty);
                Assert.That(restricted.VotesPerOption[0], Is.Zero);

                var available = Create(VoteManager.VoterEligibility.All);
                Assert.That(available.IsEligible(session), Is.True);
                available.CastVote(session, 0);
                Assert.That(available.VotesPerOption[0], Is.EqualTo(1));
                available.CastVote(session, null);
                Assert.That(available.CastVotes, Is.Empty);
                Assert.That(available.VotesPerOption[0], Is.Zero);

                available.CastVote(session, 0);
                available.Cancel();
                available.CastVote(session, 1);
                Assert.That(available.VotesPerOption[0], Is.EqualTo(1));
                Assert.That(available.VotesPerOption[1], Is.Zero);

                var ending = Create(VoteManager.VoterEligibility.All, TimeSpan.Zero);
                IVoteHandle? followUp = null;
                ending.OnFinished += (_, _) => followUp = Create(VoteManager.VoterEligibility.All);
                votes.Update();
                Assert.That(ending.Finished, Is.True);
                Assert.That(followUp, Is.Not.Null);
                Assert.That(votes.TryGetVote(followUp!.Id, out _), Is.True);
            }
            finally
            {
                foreach (var vote in created)
                {
                    if (!vote.Finished)
                        vote.Cancel();
                }
                votes.Update();

                if (previous != null)
                    Server.PlayerMan.SetAttachedEntity(session, previous);
            }
        });
        await Pair.RunUntilSynced();
    }
}
