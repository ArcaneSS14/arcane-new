// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Shared.Medical.Heart;
using Content.Arcane.Shared.Surgery;
using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Medical;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Standing;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class SurgeryRevivalPortTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestCase(false)]
    [TestCase(true)]
    public async Task OnlySurgicalBrainDefibrillationBypassesRot(bool surgery)
    {
        await SpawnTarget("MobHuman");
        var defib = await PlaceInHands("DefibrillatorCompact", enableToggleable: true);
        EntityUid brain = default;
        float integrity = 0;
        await Server.WaitAssertion(() =>
        {
            var patient = STarget!.Value;
            var bodies = Server.System<BodySystem>();
            var head = bodies.GetOrgan(patient, "Head")!.Value;
            brain = bodies.GetOrgan(patient, "Brain")!.Value;
            integrity = SComp<InternalChildOrganComponent>(brain).OrganIntegrity.Float();
            var hearts = Server.System<HeartRateSystem>();
            var heart = hearts.GetHeart(patient)!.Value;
            hearts.SetRate(heart.Owner, heart.Comp!, 0f, true);
            Server.System<MobStateSystem>().ChangeMobState(patient, MobState.Dead);
            SEntMan.EnsureComponent<RottingComponent>(patient);
            Server.System<StandingStateSystem>().Down(patient);
            SEntMan.EnsureComponent<IncisionOpenComponent>(head);
            SEntMan.EnsureComponent<SkinRetractedComponent>(head);
            SEntMan.EnsureComponent<BonesSawedComponent>(head);
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(SPlayer).SpeedModifier = 100;
            if (surgery)
                Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, head, SPlayer, "SurgeryBrainRevival", "SurgeryStepShockBrain", out var error), Is.True, error.ToString());
            else
                Server.System<SharedDefibrillatorSystem>().Zap(SEntMan.GetEntity(defib), patient, SPlayer);
        });
        await Pair.RunTicksSync(60);
        await Server.WaitAssertion(() =>
        {
            var patient = STarget!.Value;
            Assert.That(SComp<MobStateComponent>(patient).CurrentState == MobState.Dead, Is.EqualTo(!surgery));
            var remaining = SComp<InternalChildOrganComponent>(brain).OrganIntegrity.Float();
            if (surgery)
                Assert.That(remaining, Is.EqualTo(Math.Max(20, integrity - 15)).Within(0.01));
            else
                Assert.That(remaining, Is.EqualTo(integrity).Within(0.01));
        });
    }

    [Test]
    public async Task SwitchingOffWelderBeforeCompletionLeavesRoboticShellOpen()
    {
        await SpawnTarget("MobIPC");
        var welder = await PlaceInHands("Welder", enableToggleable: true);
        EntityUid head = default;
        await Server.WaitAssertion(() =>
        {
            var patient = STarget!.Value;
            head = Server.System<BodySystem>().GetOrgan(patient, "Head")!.Value;
            Server.System<StandingStateSystem>().Down(patient);
            SEntMan.EnsureComponent<IncisionOpenComponent>(head);
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, head, SPlayer, "SurgeryRoboticCloseShell", "SurgeryStepWeldShell", out var error), Is.True, error.ToString());
            Assert.That(Server.System<ItemToggleSystem>().TryDeactivate(SEntMan.GetEntity(welder)), Is.True);
        });
        await Pair.RunTicksSync(360);
        await Server.WaitAssertion(() => Assert.That(SHasComp<IncisionOpenComponent>(head), Is.True));
    }
}
