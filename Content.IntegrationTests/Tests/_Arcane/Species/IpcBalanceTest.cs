// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.IntegrationTests.Tests.Interaction;
using Content.Medical.Common.Targeting;
using Content.Shared.Body;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Implants;
using Content.Shared.Medical.SuitSensors;
using Content.Shared.Mobs.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Trauma.Shared.Silicon.Charge;
using Content.Trauma.Shared.Silicon.Components;
using Content.Trauma.Shared.Silicon.Death;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Species;

public sealed class IpcBalanceTest : InteractionTest
{
    private static readonly ProtoId<DamageTypePrototype> Heat = "Heat";

    [TestCase(true, true)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task ChairReleaseRespectsCurrentPower(bool dischargeWhileSeated, bool rechargeWhileSeated)
    {
        await Server.WaitAssertion(() =>
        {
            var ipc = SEntMan.SpawnEntity("MobIPC", MapData.GridCoords);
            var chair = SEntMan.SpawnEntity("Chair", MapData.GridCoords);
            var buckle = SEntMan.System<SharedBuckleSystem>();
            var standing = SEntMan.System<StandingStateSystem>();
            var power = SEntMan.System<SiliconChargeSystem>();
            var cells = SEntMan.System<PowerCellSystem>();
            Assert.That(cells.TryGetBatteryFromEntityOrSlot(ipc, out var cell), Is.True);

            void SetCharge(float fraction)
            {
                var battery = cell!.Value;
                SEntMan.System<SharedBatterySystem>().SetCharge(battery.AsNullable(), battery.Comp.MaxCharge * fraction);
                power.UpdateChargeState((ipc, SComp<SiliconComponent>(ipc)), (short) MathF.Round(10 * fraction), fraction == 0);
            }

            if (!dischargeWhileSeated)
                SetCharge(0);
            Assert.That(buckle.TryBuckle(ipc, null, chair), Is.True);
            if (dischargeWhileSeated)
                SetCharge(0);
            Assert.That(SComp<SiliconDownOnDeadComponent>(ipc).Dead, Is.True);
            Assert.That(standing.IsDown(ipc), Is.False, "The chair still owns the seated posture.");
            if (rechargeWhileSeated)
                SetCharge(0.05f);

            buckle.Unbuckle(ipc, null);
            Assert.That(standing.IsDown(ipc), Is.EqualTo(!rechargeWhileSeated));
            if (!rechargeWhileSeated)
                SetCharge(0.05f);
            Assert.That(SComp<SiliconDownOnDeadComponent>(ipc).Dead, Is.False);
            Assert.That(standing.IsDown(ipc), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(ipc), Is.False);
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task RemovingDischargedIpcOrChairReleasesStrapSafely(bool deleteIpc)
    {
        await Server.WaitAssertion(() =>
        {
            var ipc = SEntMan.SpawnEntity("MobIPC", MapData.GridCoords);
            var chair = SEntMan.SpawnEntity("Chair", MapData.GridCoords);
            var buckle = SEntMan.System<SharedBuckleSystem>();
            var standing = SEntMan.System<StandingStateSystem>();
            var cells = SEntMan.System<PowerCellSystem>();
            Assert.That(cells.TryGetBatteryFromEntityOrSlot(ipc, out var cell), Is.True);
            Assert.That(buckle.TryBuckle(ipc, null, chair), Is.True);

            SEntMan.System<SharedBatterySystem>().SetCharge(cell!.Value.AsNullable(), 0);
            SEntMan.System<SiliconChargeSystem>().UpdateChargeState((ipc, SComp<SiliconComponent>(ipc)), 0, true);
            Assert.That(standing.IsDown(ipc), Is.False);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(ipc), Is.False);

            SEntMan.DeleteEntity(deleteIpc ? ipc : chair);
            if (deleteIpc)
            {
                Assert.That(SEntMan.Deleted(ipc), Is.True);
                Assert.That(SEntMan.Deleted(chair), Is.False);
                Assert.That(SComp<StrapComponent>(chair).BuckledEntities, Is.Empty);
            }
            else
            {
                Assert.That(SEntMan.Deleted(chair), Is.True);
                Assert.That(SEntMan.Deleted(ipc), Is.False);
                Assert.That(buckle.IsBuckled(ipc), Is.False);
                Assert.That(standing.IsDown(ipc), Is.True);
                Assert.That(SEntMan.HasComponent<KnockedDownComponent>(ipc), Is.True);
            }
        });
    }

    [Test]
    public async Task TrackingImplantWithoutThresholdsStillReportsVitals()
    {
        await Server.WaitAssertion(() =>
        {
            var luminous = SEntMan.SpawnEntity("MobLuminousPerson", MapData.GridCoords);
            Assert.That(SEntMan.HasComponent<MobThresholdsComponent>(luminous), Is.False);
            var implant = SEntMan.System<SharedSubdermalImplantSystem>().AddImplant(luminous, "TrackingImplant");
            Assert.That(implant, Is.Not.Null);
            var sensors = SEntMan.System<SharedSuitSensorSystem>();
            sensors.SetSensor(implant!.Value, SuitSensorMode.SensorCords);
            var status = sensors.GetSensorState(implant.Value);
            Assert.That(status, Is.Not.Null);
            Assert.That(status!.Value.TotalDamageThreshold, Is.Null);
            Assert.That(status.Value.IsAlive, Is.True);
            Assert.That(status.Value.Coordinates, Is.Not.Null);
        });
    }

    [Test]
    public async Task TargetedIpcArmAndDetachedArmApplyHeatModifierOnce()
    {
        await Server.WaitAssertion(() =>
        {
            var ipc = SEntMan.SpawnEntity("MobIPC", MapData.GridCoords);
            var body = SEntMan.System<BodySystem>();
            var damage = SEntMan.System<DamageableSystem>();
            var arm = body.GetOrgan(ipc, "ArmLeft");
            Assert.That(arm, Is.Not.Null);
            var limb = arm!.Value;
            var heat = new DamageSpecifier { DamageDict = { [Heat] = 10 } };
            var before = damage.GetDamageAmount(limb, Heat);
            damage.ChangeDamage(ipc, new DamageSpecifier(heat), targetPart: TargetBodyPart.LeftArm, canMiss: false);
            var attached = damage.GetDamageAmount(limb, Heat) - before;
            Assert.That(attached.Float(), Is.EqualTo(14f));

            Assert.That(body.RemoveOrgan(ipc, limb), Is.True);
            Assert.That(body.GetBody(limb), Is.Null);
            before = damage.GetDamageAmount(limb, Heat);
            damage.ChangeDamage(limb, new DamageSpecifier(heat));
            Assert.That(damage.GetDamageAmount(limb, Heat) - before, Is.EqualTo(attached));
        });
    }
}
