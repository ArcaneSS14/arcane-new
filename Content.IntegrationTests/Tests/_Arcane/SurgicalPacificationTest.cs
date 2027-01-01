using System.Numerics;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Conditions;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.Body;
using Content.Shared.Cloning;
using Content.Shared.CombatMode;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.StatusEffect;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class SurgicalPacificationTest : GameTest
{
    [Test]
    public async Task SurgicalSourceFollowsBrainAndDoesNotOwnOtherPacification()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            var patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var recipient = SSpawnAtPosition("MobHuman", map.GridCoords);
            SComp<SurgeryTargetComponent>(patient).SepsisImmune = true;
            SComp<SurgeryTargetComponent>(recipient).SepsisImmune = true;
            var drill = SSpawnAtPosition("Drill", map.GridCoords);
            var hemostat = SSpawnAtPosition("Hemostat", map.GridCoords);
            var gun = SSpawnAtPosition(null, map.GridCoords);
            SEntMan.AddComponent<GunComponent>(gun);
            var throwable = SSpawnAtPosition(null, map.GridCoords);
            SEntMan.EnsureComponent<DamageOtherOnHitComponent>(throwable).Damage = new DamageSpecifier();
            var combat = Server.System<SharedCombatModeSystem>();
            var actionBlocker = Server.System<ActionBlockerSystem>();
            var body = Server.System<BodySystem>();
            var surgery = Server.System<SurgerySystem>();
            var pacification = Server.System<PacificationSystem>();
            var alerts = Server.System<AlertsSystem>();
#pragma warning disable CS0618
            var status = Server.System<StatusEffectsSystem>();
#pragma warning restore CS0618
            var head = body.GetOrgan(patient, "Head")!.Value;
            var brain = body.GetOrgan(patient, "Brain")!.Value;

            AssertPacification(patient, false);
            AssertActions(patient, false, true);
            ApplyStep(patient, head, true);
            AssertPacification(patient, true);
            AssertActions(patient, true, true);
            Assert.That(SEntMan.HasComponent<PacifiedComponent>(patient), Is.False);
            Assert.That(IsValid(patient, head, true), Is.False);

            // The operation has no authority over an independent disarm setting.
            var canDisarm = combat.GetCanDisarm(patient);
            combat.SetCanDisarm(patient, false);
            ApplyStep(patient, head, false);
            Assert.That(combat.GetCanDisarm(patient), Is.False);
            ApplyStep(patient, head, true);
            Assert.That(combat.GetCanDisarm(patient), Is.False);
            combat.SetCanDisarm(patient, canDisarm);

            // Removing Pax must not clear surgical pacification or its alert.
#pragma warning disable CS0618
            Assert.That(status.TryAddStatusEffect<PacifiedComponent>(patient, "Pacified", TimeSpan.FromSeconds(10), true), Is.True);
            Assert.That(status.TryRemoveStatusEffect(patient, "Pacified"), Is.True);
#pragma warning restore CS0618
            AssertPacification(patient, true);

            // Removing the surgery while Pax is active leaves Pax to its own owner.
#pragma warning disable CS0618
            Assert.That(status.TryAddStatusEffect<PacifiedComponent>(patient, "Pacified", TimeSpan.FromSeconds(10), true), Is.True);
#pragma warning restore CS0618
            ApplyStep(patient, head, false);
            AssertPacification(patient, true);
            Assert.That(IsValid(patient, head, false), Is.False);
#pragma warning disable CS0618
            Assert.That(status.TryRemoveStatusEffect(patient, "Pacified"), Is.True);
#pragma warning restore CS0618
            AssertPacification(patient, false);

            // Possession owns its temporary effect and must outlive removal of the surgery.
            ApplyStep(patient, head, true);
            Assert.That(pacification.TryApplyPossessionPacification(patient), Is.True);
            ApplyStep(patient, head, false);
            AssertPacification(patient, true);
            pacification.ReleasePossessionPacification(patient);
            AssertPacification(patient, false);

            // The transformation temporarily suppresses only the current surgical source.
            ApplyStep(patient, head, true);
            pacification.SetSurgicalPacificationSuspended(patient, true);
            AssertPacification(patient, false);
            pacification.SetSurgicalPacificationSuspended(patient, false);
            AssertPacification(patient, true);

            // Curing the transformation cannot restore a modification removed in the meantime.
            pacification.SetSurgicalPacificationSuspended(patient, true);
            ApplyStep(patient, head, false);
            pacification.SetSurgicalPacificationSuspended(patient, false);
            AssertPacification(patient, false);

            // A hard pacifism source can overlap the operation in either order.
            ApplyStep(patient, head, true);
            SEntMan.AddComponent<PacifiedComponent>(patient);
            pacification.SetCombatRestrictions(SEntity<PacifiedComponent>(patient), true, true);
            Assert.That(combat.GetCanDisarm(patient), Is.False);
            AssertActions(patient, true, false);
            ApplyStep(patient, head, false);
            Assert.That(combat.GetCanDisarm(patient), Is.False);
            AssertActions(patient, true, false);
            ApplyStep(patient, head, true);
            AssertActions(patient, true, false);
            SEntMan.RemoveComponent<PacifiedComponent>(patient);
            Assert.That(combat.GetCanDisarm(patient), Is.True);
            AssertActions(patient, true, true);
            ApplyStep(patient, head, false);
            AssertActions(patient, false, true);

            // Ordinary permanent pacification (the same component as the character trait).
            SEntMan.AddComponent<PacifiedComponent>(patient);
            ApplyStep(patient, head, true);
            pacification.SetSurgicalPacificationSuspended(patient, true);
            AssertPacification(patient, true);
            pacification.SetSurgicalPacificationSuspended(patient, false);
            SEntMan.RemoveComponent<PacifiedComponent>(patient);
            AssertPacification(patient, true);
            SEntMan.AddComponent<PacifiedComponent>(patient);
            var cloning = Server.System<SharedCloningSystem>();
            Assert.That(cloning.TryCloning(patient, null, "CloningPod", out var clone), Is.True);
            Assert.That(SEntMan.HasComponent<PacifiedComponent>(clone!.Value), Is.True);
            Assert.That(SEntMan.HasComponent<SurgicalPacificationComponent>(clone.Value), Is.False);

            Assert.That(body.RemoveOrgan(patient, brain), Is.True);
            AssertPacification(patient, true);
            Assert.That(IsValid(patient, head, true), Is.False);
            Assert.That(IsValid(patient, head, false), Is.False);

            var recipientBrain = body.GetOrgan(recipient, "Brain")!.Value;
            var recipientHead = body.GetOrgan(recipient, "Head")!.Value;
            Assert.That(body.RemoveOrgan(recipient, recipientBrain), Is.True);
            Assert.That(body.InsertOrgan(recipient, brain), Is.True);
            AssertPacification(recipient, true);
            Assert.That(SEntMan.HasComponent<PacifiedComponent>(recipient), Is.False);
            ApplyStep(recipient, recipientHead, false);
            AssertPacification(recipient, false);
            AssertPacification(patient, true);

            // The organ was mended: transferring it again does not restore the operation.
            Assert.That(body.RemoveOrgan(recipient, brain), Is.True);
            Assert.That(body.InsertOrgan(patient, brain), Is.True);
            Assert.That(SEntMan.HasComponent<SurgicalPacificationComponent>(patient), Is.False);
            AssertPacification(patient, true);

            // The trait outlives removal of the surgical source.
            ApplyStep(patient, head, true);
            ApplyStep(patient, head, false);
            AssertPacification(patient, true);

            void AssertPacification(EntityUid target, bool expected)
            {
                Assert.That(pacification.IsPacified(target), Is.EqualTo(expected));
                Assert.That(alerts.IsShowingAlert(target, "Pacified"), Is.EqualTo(expected));
                var shot = new ShotAttemptedEvent { User = target, Used = SEntity<GunComponent>(gun), Quiet = true };
                SEntMan.EventBus.RaiseLocalEvent(target, ref shot);
                Assert.That(shot.Cancelled, Is.EqualTo(expected));
            }

            void AssertActions(EntityUid target, bool restricted, bool disarmAllowed)
            {
                Assert.That(actionBlocker.CanAttack(target, surgeon), Is.EqualTo(!restricted));
                Assert.That(actionBlocker.CanAttack(target, surgeon, disarm: true), Is.EqualTo(disarmAllowed));
                var attempt = new BeforeThrowEvent(throwable, Vector2.UnitX, 1f, target);
                SEntMan.EventBus.RaiseLocalEvent(target, ref attempt);
                Assert.That(attempt.Cancelled, Is.EqualTo(restricted));
            }

            bool IsValid(EntityUid target, EntityUid targetHead, bool apply)
            {
                var operation = surgery.GetSingleton(apply ? "SurgeryPacify" : "SurgeryRemovePacification")!.Value;
                var ev = new SurgeryValidEvent(target, targetHead, surgeon);
                SEntMan.EventBus.RaiseLocalEvent(operation, ref ev);
                return !ev.Cancelled;
            }

            void ApplyStep(EntityUid target, EntityUid targetHead, bool apply)
            {
                EntProtoId stepId = apply ? "SurgeryStepPacify" : "SurgeryStepRemovePacification";
                var operation = surgery.GetSingleton(apply ? "SurgeryPacify" : "SurgeryRemovePacification")!.Value;
                var step = surgery.GetSingleton(stepId)!.Value;
                Assert.That(IsValid(target, targetHead, apply), Is.True);
                Assert.That(surgery.IsStepComplete(target, targetHead, stepId, operation), Is.False);
                var ev = new SurgeryStepEvent(surgeon, target, targetHead, apply ? drill : hemostat, operation, step, false);
                SEntMan.EventBus.RaiseLocalEvent(step, ref ev);
                Assert.That(surgery.IsStepComplete(target, targetHead, stepId, operation), Is.True);
            }
        });
    }
}
