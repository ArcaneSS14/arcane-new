#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Common.Targeting;
using Content.Medical.Shared.DoAfter;
using Content.Medical.Shared.Wounds;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Medical;
using Content.Shared.Medical.Healing;
using Content.Trauma.Shared.Knowledge.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane.Medical;

[TestOf(typeof(HealingSystem))]
public sealed class WoundHealingBudgetTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";
    private static readonly EntProtoId BluntWound = "Blunt";
    private static readonly EntProtoId FirstAid = "FirstAidKnowledge";
    [SidedDependency(Side.Server)] private readonly BodySystem _body = null!;
    [SidedDependency(Side.Server)] private readonly WoundSystem _wounds = null!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damage = null!;
    [SidedDependency(Side.Server)] private readonly SharedKnowledgeSystem _knowledge = null!;

    [TestCase(false)]
    [TestCase(true)]
    public async Task OnePackCannotSpendTheSameHealingOnTwoLimbs(bool mixedDamage)
    {
        await SpawnTarget("MobHuman");
        var pack = await PlaceInHands("Brutepack", 1);
        await Server.WaitPost(() =>
        {
            var patient = STarget!.Value;
            var brain = _knowledge.GetContainer(SPlayer)!.Value;
            _knowledge.EnsureKnowledge(brain, FirstAid);
            var selection = new GetTargetedPartEvent(patient);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref selection);
            Assert.That(selection.Part, Is.Not.Null);
            var first = selection.Part!.Value;
            var second = _body.GetOrgan(patient, "ArmLeft")!.Value;
            if (second == first)
                second = _body.GetOrgan(patient, "Torso")!.Value;
            if (mixedDamage)
                _damage.TryChangeDamage(first, new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } }, ignoreResistances: true);
            Assert.That(_wounds.TryInduceWound((first, SComp<WoundableComponent>(first)), BluntWound,
                mixedDamage ? 5 : 10, out _), Is.True);
            Assert.That(_wounds.TryInduceWound((second, SComp<WoundableComponent>(second)), BluntWound, 10, out _), Is.True);
            var uid = SEntMan.GetEntity(pack);
            var healing = SComp<HealingComponent>(uid);
            healing.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = -10 } };
            healing.Delay = TimeSpan.FromSeconds(0.1);
            SEntMan.Dirty(uid, healing);
        });
        await RunSeconds(0.2f);
        await Interact();
        await RunSeconds(0.4f);
        await Server.WaitPost(() =>
        {
            Assert.That(_wounds.TryGetBodyWounds(STarget!.Value, out var wounds), Is.True);
            Assert.That(wounds.Where(w => w.Comp.DamageType == "Blunt").Sum(w => w.Comp.WoundSeverityPoint.Int()), Is.EqualTo(10));
            var brain = _knowledge.GetContainer(SPlayer)!.Value;
            Assert.That(_knowledge.GetKnowledge(brain, FirstAid)!.Value.Comp.Experience, Is.EqualTo(4));
        });
    }

    [Test]
    public async Task RepeatedHealingKeepsTheUsersDelayModifier()
    {
        await SpawnTarget("MobHuman");
        var pack = await PlaceInHands("Brutepack", 3);
        await Server.WaitPost(() =>
        {
            var patient = STarget!.Value;
            var hand = _body.GetOrgan(SPlayer, "HandLeft")!.Value;
            SEntMan.EnsureComponent<DoAfterDelayMultiplierComponent>(hand).Multiplier = 0.8f;
            _knowledge.EnsureKnowledge(_knowledge.GetContainer(SPlayer)!.Value, FirstAid, 50);

            var selection = new GetTargetedPartEvent(patient);
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref selection);
            Assert.That(selection.Part, Is.Not.Null);
            var part = selection.Part!.Value;
            Assert.That(_wounds.TryInduceWound((part, SComp<WoundableComponent>(part)), BluntWound, 10, out _), Is.True);

            var uid = SEntMan.GetEntity(pack);
            var healing = SComp<HealingComponent>(uid);
            healing.Damage = new DamageSpecifier { DamageDict = { ["Blunt"] = -5 } };
            healing.Delay = TimeSpan.FromSeconds(1);
            SEntMan.Dirty(uid, healing);
        });

        await RunSeconds(0.2f);
        await Interact(awaitDoAfters: false);
        var started = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            var after = GetActiveHealing();
            started = after.StartTime;
            Assert.That(after.Args.Delay.TotalSeconds, Is.EqualTo(0.8).Within(0.001), "first dose");
        });

        await RunSeconds(0.9f);
        await Server.WaitPost(() =>
        {
            var after = GetActiveHealing();
            Assert.That(after.StartTime, Is.GreaterThan(started), "the first dose really completed");
            Assert.That(after.Args.Delay.TotalSeconds, Is.EqualTo(0.8).Within(0.001), "repeated dose");
        });

        Content.Shared.DoAfter.DoAfter GetActiveHealing() => SComp<DoAfterComponent>(SPlayer).DoAfters.Values
            .Single(d => !d.Cancelled && !d.Completed && d.Args.Event is HealingDoAfterEvent);
    }

}
