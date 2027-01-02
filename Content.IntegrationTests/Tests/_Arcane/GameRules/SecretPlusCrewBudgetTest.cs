using System.Linq;
using Content.Arcane.Server.GameRules.SecretPlus;
using Content.Server.Bed.Cryostorage;
using Content.Server.GameTicking;
using Content.Server.StationEvents;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;

namespace Content.IntegrationTests.Tests._Arcane.GameRules;

public sealed class SecretPlusCrewBudgetTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    [Test]
    public async Task PassiveBudgetFollowsTheAdmittedCrewsBodyNotItsGhostOrCryo()
    {
        await Server.WaitAssertion(() =>
        {
            var ticker = SEntMan.System<ServerGameTicker>();
            var session = ServerSession!;
            var minds = SEntMan.System<SharedMindSystem>();
            ticker.Respawn(session);
            var body = session.AttachedEntity!.Value;
            Assert.That(SEntMan.HasComponent<HumanoidProfileComponent>(body), Is.True);
            var mind = minds.GetMind(session.UserId)!.Value;
            var position = SEntMan.GetComponent<TransformComponent>(body).Coordinates;
            foreach (var existing in ticker.GetActiveGameRules<SecretPlusComponent>().ToArray())
                ticker.EndGameRule(existing.Owner);

            Assert.That(ticker.StartGameRule(new EntProtoId("SecretPlusLow"), out var rule), Is.True);
            var budget = SEntMan.GetComponent<SecretPlusComponent>(rule!.Value.Owner);
            var scheduler = SEntMan.System<SecretPlusSystem>();
            var events = SEntMan.System<EventManagerSystem>();

            void Tick(int living, int dead)
            {
                var before = budget.SecurityReserve;
                scheduler.Update(1f);
                var delta = -((living + events.PlayerCountBias) * budget.LivingChaosChange +
                    dead * budget.DeadChaosChange) * events.EventSpeedup * budget.ChaosChangeVariation / 2f;
                Assert.That(budget.SecurityReserve - before, Is.EqualTo(delta).Within(0.00001f));
            }

            Tick(1, 0);
            var ghost = SEntMan.SpawnEntity(ServerGameTicker.ObserverPrototypeName, position);
            minds.Visit(mind, ghost);
            Assert.That(session.AttachedEntity, Is.EqualTo(ghost));
            Tick(1, 0);
            var states = SEntMan.System<MobStateSystem>();
            states.ChangeMobState(body, MobState.Dead);
            Tick(0, 1);
            minds.UnVisit(mind);
            var brain = SEntMan.SpawnEntity("OrganHumanBrain", position);
            minds.TransferTo(mind, brain);
            Assert.That(minds.IsCharacterDeadPhysically(SEntMan.GetComponent<MindComponent>(mind)), Is.True);
            Tick(0, 1);
            var brainGhost = SEntMan.SpawnEntity(ServerGameTicker.ObserverPrototypeName, position);
            minds.Visit(mind, brainGhost);
            Assert.That(session.AttachedEntity, Is.EqualTo(brainGhost));
            Tick(0, 1);
            minds.UnVisit(mind);
            minds.TransferTo(mind, body);
            states.ChangeMobState(body, MobState.Alive);
            Tick(1, 0);

            var cryo = SEntMan.SpawnEntity("CryogenicSleepUnit", position);
            var contained = SEntMan.EnsureComponent<CryostorageContainedComponent>(body);
            contained.Cryostorage = cryo;
            var storage = SEntMan.System<CryostorageSystem>();
            storage.HandleEnterCryostorage((body, contained), session.UserId);
            Assert.That(storage.IsInPausedMap(body), Is.True);
            Tick(0, 0);

            // A new mind in a humanoid guest body has never been assigned a crew job.
            minds.WipeMind(session);
            var guest = SEntMan.SpawnEntity("MobHuman", position);
            var guestMind = minds.CreateMind(session.UserId);
            minds.TransferTo(guestMind, guest);
            Assert.That(session.AttachedEntity, Is.EqualTo(guest));
            Tick(0, 0);
        });
    }
}
