using Content.Arcane.Shared.Flight;
using Content.Client.Actions;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Movement.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Species;

public sealed class HarpyFlightTest : InteractionTest
{
    private static readonly EntProtoId Harpy = "MobHarpy";

    protected override string PlayerPrototype => Harpy.Id;

    [Test]
    public async Task SustainedFlightExhaustsStaminaAndLands()
    {
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var flight = CComp<FlightComponent>(CPlayer);
            Assert.That(flight.ToggleActionEntity, Is.Not.Null);
            var actions = CEntMan.System<ActionsSystem>();
            actions.TriggerAction(actions.GetAction(flight.ToggleActionEntity!.Value)!.Value);
        });
        await RunUntilSynced();
        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
        {
            var flight = SComp<FlightComponent>(SPlayer);
            var stamina = SComp<StaminaComponent>(SPlayer);
            Assert.That(flight.On, Is.True);
            Assert.That(stamina.ActiveDrains.ContainsKey(flight.StaminaDrainKey), Is.True);
            var drain = stamina.ActiveDrains[flight.StaminaDrainKey].DrainRate;
            Assert.That(drain, Is.GreaterThan(0f));
            Assert.That(drain, Is.EqualTo(flight.StaminaDrainRate).Within(0.001f));
            var movement = SComp<MovementSpeedModifierComponent>(SPlayer);
            Assert.That(movement.WeightlessSprintSpeed,
                Is.EqualTo(movement.BaseSprintSpeed * movement.BaseWeightlessModifier * flight.SpeedModifier).Within(0.001f));
            // Leave half a second of flight instead of simulating a full stamina bar.
            SEntMan.System<SharedStaminaSystem>().TakeStaminaDamage(SPlayer,
                stamina.CritThreshold - stamina.StaminaDamage - drain / 2f, stamina, visual: false, ignoreResist: true);
            Assert.That(stamina.Critical, Is.False);
        });
        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            var flight = SComp<FlightComponent>(SPlayer);
            var stamina = SComp<StaminaComponent>(SPlayer);
            Assert.That(stamina.Critical, Is.True);
            Assert.That(flight.On, Is.False);
            Assert.That(stamina.ActiveDrains.ContainsKey(flight.StaminaDrainKey), Is.False);
        });
    }
}
