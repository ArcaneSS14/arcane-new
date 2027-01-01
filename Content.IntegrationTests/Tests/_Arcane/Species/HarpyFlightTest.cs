using Content.Arcane.Shared.Flight;
using Content.Client.Actions;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory;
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

    [Test]
    public async Task MiliraClothingDoesNotImproveHarpyFlight()
    {
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<MiliraFlightClothingFitComponent>(CPlayer), Is.False);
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
            var movement = SComp<MovementSpeedModifierComponent>(SPlayer);
            var inventory = SEntMan.System<InventorySystem>();
            var stamina = SComp<StaminaComponent>(SPlayer);
            var acceleration = movement.WeightlessAcceleration;
            Assert.That(flight.On, Is.True);

            void AssertFlight(float drainMultiplier, float accelerationMultiplier)
            {
                Assert.That(stamina.ActiveDrains[flight.StaminaDrainKey].DrainRate,
                    Is.EqualTo(flight.StaminaDrainRate * drainMultiplier).Within(0.001f));
                Assert.That(movement.WeightlessAcceleration,
                    Is.EqualTo(acceleration * accelerationMultiplier).Within(0.001f));
            }

            AssertFlight(1f, 1f);
            foreach (var (prototype, slot) in new[]
                     {
                         ("ClothingUniformJumpskirtMiliraLayeredDress", "jumpsuit"),
                         ("ClothingUniformJumpsuitMiliraLight", "jumpsuit"),
                         ("ClothingUniformJumpsuitMiliraDark", "jumpsuit"),
                         ("ClothingOuterArmorMiliraSecShort", "outerClothing"),
                         ("ClothingOuterArmorMiliraSecLong", "outerClothing"),
                     })
            {
                var item = SSpawnAtPosition(prototype, MapData.GridCoords);
                var modifier = SComp<FlightClothingModifierComponent>(item);
                modifier.StaminaDrainModifier = 0.8f;
                modifier.SpeedModifier = 1.15f;
                SEntMan.Dirty(item, modifier);
                Assert.That(inventory.TryEquip(SPlayer, item, slot), Is.True);
                AssertFlight(1f, 1f);
                Assert.That(inventory.TryUnequip(SPlayer, slot, out _), Is.True);
                AssertFlight(1f, 1f);
            }

            // Both pieces must remain ordinary wearable equipment, with neither flight bonus applied.
            var uniform = SSpawnAtPosition("ClothingUniformJumpsuitMiliraLight", MapData.GridCoords);
            var vest = SSpawnAtPosition("ClothingOuterArmorMiliraSecShort", MapData.GridCoords);
            foreach (var item in new[] { uniform, vest })
            {
                var modifier = SComp<FlightClothingModifierComponent>(item);
                modifier.StaminaDrainModifier = 0.8f;
                modifier.SpeedModifier = 1.15f;
                SEntMan.Dirty(item, modifier);
            }
            Assert.That(inventory.TryEquip(SPlayer, uniform, "jumpsuit"), Is.True);
            Assert.That(inventory.TryEquip(SPlayer, vest, "outerClothing"), Is.True);
            AssertFlight(1f, 1f);
            Assert.That(inventory.TryUnequip(SPlayer, "jumpsuit", out _), Is.True);
            Assert.That(inventory.TryUnequip(SPlayer, "outerClothing", out _), Is.True);

            // A future item without a wearer restriction still uses the generic flight-clothing contract.
            var generic = SComp<FlightClothingModifierComponent>(uniform);
            generic.WearerWhitelist = null;
            generic.SpeedModifier = 1.15f;
            generic.StaminaDrainModifier = 0.8f;
            SEntMan.Dirty(uniform, generic);
            Assert.That(inventory.TryEquip(SPlayer, uniform, "jumpsuit"), Is.True);
            AssertFlight(generic.StaminaDrainModifier, generic.SpeedModifier);
            Assert.That(inventory.TryUnequip(SPlayer, "jumpsuit", out _), Is.True);
            AssertFlight(1f, 1f);
        });
    }
}
