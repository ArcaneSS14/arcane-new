// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Arcane.Shared.Medical.Heart;
using Content.Arcane.Shared.Surgery;
using Content.Medical.Shared.Body;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Medical.Shared.Traumas;
using Content.Medical.Common.Body;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.FixedPoint;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Medical;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class BrainDeathPortTest : GameTest
{
    [Test]
    public async Task DeadBrainStaysInSkullAndNeurosurgeryRestoresRevival()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default, surgeon = default, brain = default;
        var remaining = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            brain = Server.System<BodySystem>().GetOrgan(patient, "Brain")!.Value;
            Assert.That(SComp<InternalChildOrganComponent>(brain).IntegrityCap, Is.GreaterThan(FixedPoint2.Zero));
            DamageBrain(patient, brain);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(brain), Is.True);
            Assert.That(Server.System<BodySystem>().GetOrgan(patient, "Brain"), Is.EqualTo(brain));
            Assert.That(SComp<InternalChildOrganComponent>(brain).OrganIntegrity, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(SHasComp<SurgicalBrainDeathComponent>(patient), Is.True);
            Assert.That(SHasComp<DebrainedComponent>(patient), Is.True);
            Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.EqualTo(MobState.Dead));
            Server.System<MobStateSystem>().ChangeMobState(patient, MobState.Alive);
            Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.EqualTo(MobState.Dead));
            Shock(patient, surgeon);
            Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.EqualTo(MobState.Dead));

            var head = Server.System<BodySystem>().GetOrgan(patient, "Head")!.Value;
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, head, surgeon, "SurgeryBrainRevival", "SurgeryStepShockBrain", out _), Is.False);
            SEntMan.EnsureComponent<IncisionOpenComponent>(head);
            SEntMan.EnsureComponent<SkinRetractedComponent>(head);
            SEntMan.EnsureComponent<BleedersClampedComponent>(head);
            SEntMan.EnsureComponent<BonesSawedComponent>(head);
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(surgeon).SpeedModifier = 100;
            var hemostat = SSpawnAtPosition("Hemostat", map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(surgeon, hemostat, checkActionBlocker: false), Is.True);
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, head, surgeon, "SurgeryTreatBrain", "SurgeryStepTreatBrain", out var error), Is.True, error.ToString());
            remaining = SComp<DoAfterComponent>(surgeon).DoAfters.Values
                .Where(after => !after.Completed && !after.Cancelled)
                .Select(after => after.StartTime + after.Args.Delay - SGameTiming.CurTime)
                .DefaultIfEmpty().Max();
        });
        await RunSeconds((float) Math.Max(0, remaining.TotalSeconds) + 0.1f);
        await Server.WaitAssertion(() =>
        {
            var organ = SComp<InternalChildOrganComponent>(brain);
            Assert.That(organ.OrganIntegrity, Is.EqualTo(organ.IntegrityCap));
            Assert.That(SHasComp<SurgicalBrainDeathComponent>(patient), Is.False);
            Assert.That(SHasComp<DebrainedComponent>(patient), Is.False);
            Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.EqualTo(MobState.Dead));
            Shock(patient, surgeon);
            Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.Not.EqualTo(MobState.Dead));
        });
    }

    private void DamageBrain(EntityUid patient, EntityUid brain)
    {
        Assert.That(Server.System<TraumaSystem>().TryCreateOrganDamageModifier(brain, SComp<InternalChildOrganComponent>(brain).IntegrityCap, patient, "BrainDeathTest"), Is.True);
    }

    private void Shock(EntityUid patient, EntityUid surgeon)
    {
        var defib = SSpawnAtPosition("DefibrillatorCompact", SComp<TransformComponent>(surgeon).Coordinates);
        Assert.That(Server.System<ItemToggleSystem>().TryActivate(defib), Is.True);
        var hearts = Server.System<HeartRateSystem>();
        var heart = hearts.GetHeart(patient)!.Value;
        hearts.SetRate(heart.Owner, heart.Comp!, 0, true);
        Server.System<SharedDefibrillatorSystem>().Zap(defib, patient, surgeon);
    }
}
