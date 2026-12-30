#nullable enable
using System.Linq;
using Content.Arcane.Shared.LimbGnawing;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Common.Body;
using Content.Medical.Shared.Body;
using Content.Server.NPC.HTN;
using Content.Shared.Body;
using Content.Shared.DoAfter;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Nutrition.Prototypes;
using Content.Shared.Verbs;
using Content.Trauma.Common.CCVar;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class LimbGnawingPortTest : InteractionTest
{
    private static readonly ProtoId<SatiationTypePrototype> Hunger = "Hunger";
    protected override string PlayerPrototype => "TestArcaneGnawer";

    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  parent: MobMouse
  id: TestArcaneGnawer
  components:
  - type: LimbGnawer
  - type: Respirator
    updateInterval: 1000
  - type: Godmode
- type: entity
  parent: MobHuman
  id: TestArcaneGnawHuman
  components:
  - type: Respirator
    updateInterval: 1000
""";

    [Test]
    public async Task MouseCompoundAnimalsCannotGnaw()
    {
        var corpse = ToServer(await Spawn("TestArcaneGnawHuman"));
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<MobStateSystem>().ChangeMobState(corpse, MobState.Dead);
            Assert.That(SEntMan.HasComponent<GnawableCorpseComponent>(corpse), Is.True);

            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var verbs = SEntMan.System<SharedVerbSystem>();
            var gnawVerb = Loc.GetString("limb-gnaw-verb");
            foreach (var id in new[] { "MobMouse", "MobMouse2", "MobMousePlague", "MobSnail", "MobClownGoblin" })
            {
                var animal = SEntMan.SpawnAtPosition(id, SEntMan.GetCoordinates(PlayerCoords));
                Assert.That(SEntMan.HasComponent<LimbGnawerComponent>(animal), Is.False, id);
                var animalVerbs = verbs.GetLocalVerbs(corpse, animal, typeof(AlternativeVerb), force: true);
                Assert.That(animalVerbs.Select(verb => verb.Text), Does.Not.Contain(gnawVerb), id);

                var root = SEntMan.GetComponent<HTNComponent>(animal).RootTask.Task;
                var tasks = prototypes.Index(root).Branches.SelectMany(branch => branch.Tasks).OfType<HTNCompoundTask>();
                Assert.That(tasks.Select(task => task.Task.Id), Does.Not.Contain("GnawCorpseCompound"), id);
            }
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task CompetingGnawersCannotDuplicateTheLastPartAndRemovedAbilitiesCannotAct(bool removeAbilities)
    {
        var corpse = ToServer(await Spawn("TestArcaneGnawHuman"));
        EntityUid last = default;
        var delay = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.System<BodySystem>();
            var parts = Parts(corpse);
            last = parts[0];
            foreach (var part in parts.Skip(1))
                Assert.That(body.RemoveOrgan(corpse, part), Is.True);
            SEntMan.System<MobStateSystem>().ChangeMobState(corpse, MobState.Dead);
            Assert.That(Parts(corpse), Has.Length.EqualTo(1));

            var first = SEntMan.SpawnAtPosition("TestArcaneGnawer", SEntMan.GetCoordinates(PlayerCoords));
            var second = SEntMan.SpawnAtPosition("TestArcaneGnawer", SEntMan.GetCoordinates(PlayerCoords));
            SEntMan.RemoveComponent<HTNComponent>(first);
            SEntMan.RemoveComponent<HTNComponent>(second);
            var firstDelay = StartGnaw(first, corpse);
            var secondDelay = StartGnaw(second, corpse);
            delay = firstDelay > secondDelay ? firstDelay : secondDelay;
            if (removeAbilities)
            {
                SEntMan.RemoveComponent<LimbGnawerComponent>(first);
                SEntMan.RemoveComponent<LimbGnawerComponent>(second);
            }
        });
        await RunSeconds((float) delay.TotalSeconds + 0.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Parts(corpse), Has.Length.EqualTo(removeAbilities ? 1 : 0));
            Assert.That(SEntMan.EntityExists(last), Is.True);
            Assert.That(SEntMan.System<BodySystem>().GetBody(last), Is.EqualTo(removeAbilities ? corpse : (EntityUid?) null));
            Assert.That(SEntMan.HasComponent<GnawableCorpseComponent>(corpse), Is.EqualTo(removeAbilities));
        });
    }

    private EntityUid[] Parts(EntityUid body)
        => SEntMan.System<BodyPartSystem>().GetBodyParts(body)
            .Where(part => part.Comp.PartType is BodyPartType.Hand or BodyPartType.Foot or BodyPartType.Arm or BodyPartType.Leg)
            .Select(part => part.Owner).ToArray();

    private TimeSpan StartGnaw(EntityUid user, EntityUid corpse)
    {
        var verbs = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(corpse, user, typeof(AlternativeVerb), force: true);
        var verb = verbs.SingleOrDefault(value => value.Text == Loc.GetString("limb-gnaw-verb"));
        Assert.That(verb, Is.Not.Null,
            $"alive={SEntMan.System<MobStateSystem>().IsAlive(user)} dead={SEntMan.System<MobStateSystem>().IsDead(corpse)} " +
            $"gnawer={SEntMan.HasComponent<LimbGnawerComponent>(user)} tracked={SEntMan.HasComponent<LimbGnawingTargetComponent>(corpse)} " +
            $"marker={SEntMan.HasComponent<GnawableCorpseComponent>(corpse)} parts={Parts(corpse).Length} " +
            $"linked={Parts(corpse).Count(part => SEntMan.System<BodySystem>().GetBody(part) == corpse)} " +
            $"verbs={string.Join(',', verbs.Select(value => value.Text))}");
        Assert.That(verb!.Act, Is.Not.Null);
        verb.Act!();
        var active = SEntMan.GetComponent<DoAfterComponent>(user).DoAfters.Values
            .SingleOrDefault(value => value.Args.Event is LimbGnawDoAfterEvent && !value.Cancelled && !value.Completed);
        Assert.That(active, Is.Not.Null, "The gnaw verb must start its real do-after.");
        return active!.Args.Delay;
    }
}
