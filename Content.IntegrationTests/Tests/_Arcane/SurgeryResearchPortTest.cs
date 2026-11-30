// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Shared.Surgery;
using Content.Arcane.Shared.Surgery.Tools;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Medical.Shared.Wounds;
using Content.Shared.Body;
using Content.Shared.Body.Events;
using Content.Shared.Damage;
using Content.Shared.Damage.Events;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Research.Components;
using Content.Shared.Standing;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Electrocution;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class SurgeryResearchPortTest : GameTest
{
    [TestCase("knockdown")]
    [TestCase("paralyze-add")]
    [TestCase("paralyze-update")]
    [TestCase("stamcrit")]
    public async Task NerveSplicingScalesTheRealNativeDisablePathsOnce(string operation)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var subject = SSpawnAtPosition("MobHuman", map.GridCoords);
            var nerves = SEntMan.EnsureComponent<NerveBiowareComponent>(subject);
            nerves.StunMultiplier = 0.5f;
            var stun = Server.System<SharedStunSystem>();
            var expected = 5.0;
            switch (operation)
            {
                case "knockdown": Assert.That(stun.TryKnockdown(subject, TimeSpan.FromSeconds(10), force: true), Is.True); break;
                case "paralyze-add": Assert.That(stun.TryAddParalyzeDuration(subject, TimeSpan.FromSeconds(10)), Is.True); break;
                case "paralyze-update": Assert.That(stun.TryUpdateParalyzeDuration(subject, TimeSpan.FromSeconds(10)), Is.True); break;
                case "stamcrit":
                    Server.System<Content.Shared.Damage.Systems.SharedStaminaSystem>().TakeStaminaDamage(subject, 1000);
                    expected = SComp<Content.Shared.Damage.Components.StaminaComponent>(subject).StunTime.TotalSeconds * 0.5;
                    break;
            }
            double duration;
            if (Server.System<StatusEffectsSystem>().TryGetStatusEffect(subject, "StatusEffectStunned", out var effect))
                duration = (SComp<Content.Shared.StatusEffectNew.Components.StatusEffectComponent>(effect!.Value).EndEffectTime!.Value - SGameTiming.CurTime).TotalSeconds;
            else
                duration = (SComp<Content.Shared.Stunnable.KnockedDownComponent>(subject).NextUpdate - SGameTiming.CurTime).TotalSeconds;
            Assert.That(duration, Is.EqualTo(expected).Within(0.05));
        });
    }

    private static readonly ProtoId<NpcFactionPrototype> ResearchFaction = "Syndicate";

    [Test]
    public async Task RoboticHeadUsesMechanicalOpeningAndMechanicalOrganPrerequisites()
    {
        var map = await Pair.CreateTestMap();
        EntityUid surgeon = default, patient = default, head = default;
        await Server.WaitAssertion(() =>
        {
            surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            patient = SSpawnAtPosition("MobIPC", map.GridCoords);
            head = Server.System<BodySystem>().GetOrgan(patient, "Head")!.Value;
            Assert.That(SHasComp<RoboticBodyPartComponent>(head), Is.True);
            Server.System<StandingStateSystem>().Down(patient);
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(surgeon).SpeedModifier = 100;
            var scalpel = SSpawnAtPosition("Scalpel", map.GridCoords);
            var hands = Server.System<SharedHandsSystem>();
            Assert.That(hands.TryPickup(surgeon, scalpel, checkActionBlocker: false), Is.True);
            var surgery = Server.System<SurgerySystem>();
            Assert.That(surgery.TryDoSurgeryStep(patient, head, surgeon, "SurgeryOpenIncision", "SurgeryStepOpenIncisionScalpel", out _), Is.False);
            Assert.That(hands.TryDrop(surgeon, scalpel), Is.True);
            var screwdriver = SSpawnAtPosition("Screwdriver", map.GridCoords);
            Assert.That(SHasComp<SurgeryScrewdriverComponent>(screwdriver), Is.True);
            Assert.That(hands.TryPickup(surgeon, screwdriver, checkActionBlocker: false), Is.True);
            Assert.That(surgery.TryDoSurgeryStep(patient, head, surgeon, "SurgeryRoboticOpenShell", "SurgeryStepUnscrewShell", out var error), Is.True, error.ToString());
        });
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<IncisionOpenComponent>(head), Is.True);
            var surgery = Server.System<SurgerySystem>();
            var remove = surgery.GetSingleton("SurgeryRemoveBorgBrain")!.Value;
            var next = surgery.GetNextStep(patient, head, remove, surgeon);
            Assert.That(next, Is.Not.Null);
            Assert.That(next!.Value.Surgery.Owner, Is.EqualTo(surgery.GetSingleton("SurgeryRoboticOpenShell")));
            Assert.That(next.Value.Surgery.Comp.Steps[next.Value.Step].Id, Is.EqualTo("SurgeryStepOpenHatch"));
        });
    }

    [Test]
    public async Task ResearchFollowsTheSurgeonsFactionAndBiowareChangesRealStunAndBleeding()
    {
        var map = await Pair.CreateTestMap();
        EntityUid surgeon = default, patient = default;
        await Server.WaitAssertion(() =>
        {
            surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var other = SSpawnAtPosition("MobHuman", map.GridCoords);
            CreateResearch(surgeon, "ExperimentalSurgery");
            var torso = Server.System<BodySystem>().GetOrgan(patient, "Torso")!.Value;
            PrepareTorso(patient, torso);
            var tools = Server.System<Content.Arcane.Server.Surgery.SurgeryToolSystem>();
            Assert.That(tools.GetValidSurgeries(patient, torso, surgeon), Does.Contain((EntProtoId) "SurgeryVeinThreading"));
            Assert.That(tools.GetValidSurgeries(patient, torso, other), Does.Not.Contain((EntProtoId) "SurgeryVeinThreading"));
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(surgeon).SpeedModifier = 100;
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, torso, surgeon, "SurgeryVeinThreading", "SurgeryStepThreadVeins", out var error), Is.True, error.ToString());
        });
        await Pair.RunTicksSync(120);
        await Server.WaitAssertion(() =>
        {
            var bleed = new BleedModifierEvent(8, 0);
            SEntMan.EventBus.RaiseLocalEvent(patient, ref bleed);
            Assert.That(bleed.BleedAmount, Is.EqualTo(2));
            var torso = Server.System<BodySystem>().GetOrgan(patient, "Torso")!.Value;
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, torso, surgeon, "SurgeryNerveSplicing", "SurgeryStepSpliceNerves", out var error), Is.True, error.ToString());
        });
        await Pair.RunTicksSync(120);
        await Server.WaitAssertion(() =>
        {
            var stamina = new BeforeStaminaDamageEvent(10);
            SEntMan.EventBus.RaiseLocalEvent(patient, ref stamina);
            Assert.That(stamina.Value, Is.EqualTo(8));
            Assert.That(Server.System<SharedStunSystem>().TryAddStunDuration(patient, TimeSpan.FromSeconds(10)), Is.True);
            Assert.That(Server.System<StatusEffectsSystem>().TryGetStatusEffect(patient, "StatusEffectStunned", out var effect), Is.True);
            var status = SComp<Content.Shared.StatusEffectNew.Components.StatusEffectComponent>(effect!.Value);
            Assert.That((status.EndEffectTime!.Value - SGameTiming.CurTime).TotalSeconds, Is.EqualTo(5).Within(0.05));
        });
    }

    [Test]
    public async Task AdvancedTendingActuallyHealsBothBruteAndBurnWounds()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default, torso = default;
        float brute = 0, burn = 0, flatTreatment = 0;
        await Server.WaitAssertion(() =>
        {
            var surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            torso = Server.System<BodySystem>().GetOrgan(patient, "Torso")!.Value;
            CreateResearch(surgeon, "AdvancedSurgery");
            Server.System<StandingStateSystem>().Down(patient);
            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(surgeon).SpeedModifier = 100;
            Server.System<DamageableSystem>().ChangeDamage(torso,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 20, ["Heat"] = 20 } }, ignoreResistances: true);
            var wounds = Server.System<WoundSystem>();
            brute = wounds.GetWoundableSeverityPoint(torso, damageGroup: "Brute", healable: true).Float();
            burn = wounds.GetWoundableSeverityPoint(torso, damageGroup: "Burn", healable: true).Float();
            Assert.That(brute, Is.GreaterThan(0));
            Assert.That(burn, Is.GreaterThan(0));
            var tool = SSpawnAtPosition("Hemostat", map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(surgeon, tool, checkActionBlocker: false), Is.True);
            var step = Server.System<SurgerySystem>().GetSingleton("SurgeryStepRepairAllTissue")!.Value;
            flatTreatment = SComp<Content.Medical.Shared.Surgery.Effects.Step.SurgeryTendWoundsEffectComponent>(step).Damage.GetTotal().Float();
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, torso, surgeon, "SurgeryTendWoundsCombo", "SurgeryStepRepairAllTissue", out var error), Is.True, error.ToString());
        });
        Assert.That(flatTreatment, Is.EqualTo(-17f).Within(0.01f), "Combined wound treatment must retain its fixed healing amount.");
        await Pair.RunTicksSync(60);
        await Server.WaitAssertion(() =>
        {
            var wounds = Server.System<WoundSystem>();
            Assert.That(wounds.GetWoundableSeverityPoint(torso, damageGroup: "Brute", healable: true).Float(), Is.LessThan(brute));
            Assert.That(wounds.GetWoundableSeverityPoint(torso, damageGroup: "Burn", healable: true).Float(), Is.LessThan(burn));
        });
    }

    [Test]
    public async Task DissectionCreditsTheSurgeonsServerAndCannotReuseTheCorpse()
    {
        var map = await Pair.CreateTestMap();
        EntityUid surgeon = default, patient = default, torso = default, server = default;
        int points = 0;
        await Server.WaitAssertion(() =>
        {
            surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            torso = Server.System<BodySystem>().GetOrgan(patient, "Torso")!.Value;
            server = CreateResearch(surgeon, "OldstationSurgery");
            Server.System<MobStateSystem>().ChangeMobState(patient, MobState.Dead);
            Server.System<StandingStateSystem>().Down(patient);
            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(surgeon).SpeedModifier = 100;
            var scanner = SSpawnAtPosition("ExperiScanner", map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(surgeon, scanner, checkActionBlocker: false), Is.True);
            points = SComp<ResearchServerComponent>(server).Points;
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, torso, surgeon, "SurgeryExperimentalDissection", "SurgeryStepExperimentalDissection", out var error), Is.True, error.ToString());
        });
        await Pair.RunTicksSync(60);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<SurgicallyDissectedComponent>(patient), Is.True);
            Assert.That(SComp<ResearchServerComponent>(server).Points, Is.GreaterThanOrEqualTo(points + 500));
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, torso, surgeon, "SurgeryExperimentalDissection", "SurgeryStepExperimentalDissection", out _), Is.False);
        });
    }

    [Test]
    public async Task GroundedNervesTakeReducedShockDamageWithoutElectrocutionStatus()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default;
        await Server.WaitAssertion(() =>
        {
            var surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var torso = Server.System<BodySystem>().GetOrgan(patient, "Torso")!.Value;
            CreateResearch(surgeon, "ExperimentalSurgery");
            PrepareTorso(patient, torso);
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(surgeon).SpeedModifier = 100;
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, torso, surgeon, "SurgeryNerveGrounding", "SurgeryStepGroundNerves", out var error), Is.True, error.ToString());
        });
        await Pair.RunTicksSync(120);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<NerveBiowareComponent>(patient).ShockImmune, Is.True);
            var control = SSpawnAtPosition("MobHuman", map.GridCoords);
            var electrocution = Server.System<Content.Server.Electrocution.ElectrocutionSystem>();
            var before = BurnDamage(patient);
            Assert.That(electrocution.TryDoElectrocution(patient, null, 20, TimeSpan.FromSeconds(2), true), Is.True);
            Assert.That(electrocution.TryDoElectrocution(control, null, 20, TimeSpan.FromSeconds(2), true), Is.True);
            var groundedDamage = BurnDamage(patient) - before;
            Assert.That(groundedDamage, Is.GreaterThan(0));
            Assert.That(groundedDamage, Is.LessThan(BurnDamage(control)));
            Assert.That(SHasComp<ElectrocutedComponent>(patient), Is.False);
            Assert.That(SHasComp<ElectrocutedComponent>(control), Is.True);
        });
    }

    private float BurnDamage(EntityUid patient)
    {
        var total = 0f;
        foreach (var part in Server.System<Content.Medical.Shared.Body.BodyPartSystem>().GetBodyParts(patient))
            total += Server.System<WoundSystem>().GetWoundableSeverityPoint(part.Owner, damageGroup: "Burn").Float();
        return total;
    }

    private EntityUid CreateResearch(EntityUid surgeon, string technology)
    {
        var server = SSpawnAtPosition("ResearchAndDevelopmentServer", SComp<TransformComponent>(surgeon).Coordinates);
        var access = SComp<SurgeryResearchServerComponent>(server);
        access.Faction = ResearchFaction;
        access.StationCrew = false;
        Server.System<NpcFactionSystem>().AddFaction(surgeon, ResearchFaction);
        Server.System<Content.Server.Research.Systems.ResearchSystem>().AddTechnology(server, technology);
        return server;
    }

    private void PrepareTorso(EntityUid patient, EntityUid torso)
    {
        Server.System<StandingStateSystem>().Down(patient);
        SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
        SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
        SEntMan.EnsureComponent<BonesSawedComponent>(torso);
        SEntMan.EnsureComponent<BonesOpenComponent>(torso);
        SEntMan.EnsureComponent<OrgansIncisedComponent>(torso);
    }
}
