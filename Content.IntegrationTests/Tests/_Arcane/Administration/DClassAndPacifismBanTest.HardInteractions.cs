#nullable enable
using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.IgnitionSource;
using Content.Server.Kitchen.Components;
using Content.Server.Kitchen.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared._Arcane.Administration;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.IgnitionSource;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Spillable;
using Content.Shared.Tools;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    private static readonly ProtoId<ToolQualityPrototype> WeldingQuality = "Welding";

    [Test]
    public async Task HardRestrictionsAllowPullingAndRefillingAnUnlitWelder()
    {
        await CreateBan(BanType.HardPacifism);
        await Server.WaitAssertion(() =>
        {
            var fuelTank = SpawnOnMap("WeldingFuelTankFull");
            var waterTank = SpawnOnMap("WaterTank");
            AssertInteraction(waterTank, false);
            var pulling = SEntMan.System<PullingSystem>();
            foreach (var target in new[] { fuelTank, waterTank })
            {
                Assert.That(pulling.TryStartPull(_body, target), Is.True, SToPrettyString(target));
                Assert.That(pulling.TryStopPull(target, SComp<PullableComponent>(target), _body, ignoreGrab: true), Is.True);
            }
            foreach (var target in new[] { SpawnOnMap("ChemMaster"), SpawnOnMap("WeaponPistolMk58") })
            {
                var pull = new InteractionAttemptEvent(_body, target) { IsPulling = true };
                SEntMan.EventBus.RaiseLocalEvent(_body, ref pull);
                Assert.That(pull.Cancelled, Is.False);
            }

            var welder = SpawnOnMap("Welder");
            Assert.That(Hands.TryPickup(_body, welder), Is.True);
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            var tool = SComp<WelderComponent>(welder);
            Assert.That(solutions.TryGetSolution(welder, tool.FuelSolutionName, out var fuel), Is.True);
            solutions.RemoveReagent(fuel!.Value, tool.FuelReagent, 20);
            var before = fuel.Value.Comp.Solution.Volume;
            AssertInteraction(fuelTank, false);
            Assert.That(SEntMan.System<SharedInteractionSystem>().InteractUsing(_body, welder, fuelTank,
                TestMap!.GridCoords), Is.True);
            Assert.That(fuel.Value.Comp.Solution.Volume, Is.GreaterThan(before));

            var toggle = SEntMan.System<ItemToggleSystem>();
            Assert.That(toggle.Toggle(welder, _body), Is.True);
            Assert.That(SEntMan.System<SharedToolSystem>().HasQuality(welder, WeldingQuality), Is.True);
            var damageable = SEntMan.System<DamageableSystem>();
            var damage = damageable.GetTotalDamage(fuelTank);
            var unsafeUse = new InteractUsingEvent(_body, welder, fuelTank, TestMap.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(fuelTank, unsafeUse);
            Assert.That(unsafeUse.Handled, Is.True);
            Assert.That(damageable.GetTotalDamage(fuelTank), Is.EqualTo(damage));
            Assert.That(toggle.Toggle(welder, _body), Is.True);
            AssertInteraction(fuelTank, false);
        });
    }

    [Test]
    public async Task HardRestrictionsRejectOutgoingInjectionsAndKeepSelfTreatment()
    {
        EntityUid syringe = default;
        EntityUid other = default;
        Entity<SolutionComponent> solution = default!;
        var drawDelay = TimeSpan.Zero;
        var selfDelay = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            syringe = SpawnOnMap("Syringe");
            other = SpawnOnMap("MobHuman");
            Assert.That(Hands.TryPickup(_body, syringe), Is.True);
            var injectors = SEntMan.System<InjectorSystem>();
            solution = injectors.GetSolutionEnt((syringe, SComp<InjectorComponent>(syringe)))!.Value;
            Assert.That(SEntMan.System<SharedSolutionContainerSystem>().TryAddReagent(solution, "Plasma", 15), Is.True);
            SetSyringeMode(syringe, InjectorBehavior.Inject);
            var started = new AfterInteractEvent(_body, syringe, other, TestMap!.GridCoords, true);
            SEntMan.EventBus.RaiseLocalEvent(syringe, started);
            Assert.That(SComp<DoAfterComponent>(_body).DoAfters, Is.Not.Empty);
        });
        await CreateBan(BanType.HardPacifism);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Hands.EnumerateHeld(_body), Does.Contain(syringe));
            var pending = SComp<DoAfterComponent>(_body).DoAfters.Count;
            foreach (var target in new[] { SpawnOnMap("PowerCellHigh"), SpawnOnMap("Beaker"), SpawnOnMap("FoodBurgerPlain"), other })
            {
                var attempt = new AfterInteractEvent(_body, syringe, target, TestMap!.GridCoords, true);
                SEntMan.EventBus.RaiseLocalEvent(syringe, attempt);
                Assert.That(attempt.Handled, Is.True);
                Assert.That(SComp<DoAfterComponent>(_body).DoAfters.Count, Is.EqualTo(pending));
                Assert.That(solution.Comp!.Solution.Volume, Is.EqualTo(FixedPoint2.New(15)));
                if (STryComp<RiggableComponent>(target, out var riggable))
                    Assert.That(riggable.IsRigged, Is.False);
            }
        });
        await Pair.RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(solution.Comp!.Solution.Volume, Is.EqualTo(FixedPoint2.New(15)), "A ban issued during injection must stop completion.");
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            solutions.RemoveAllSolution(solution);
            SetSyringeMode(syringe, InjectorBehavior.Draw);
            var restriction = SComp<PunishmentRestrictionComponent>(_body);
            restriction.NextPopupTime = TimeSpan.Zero;
            SEntMan.EventBus.RaiseLocalEvent(syringe, new AfterInteractEvent(_body, syringe, other, TestMap!.GridCoords, true));
            Assert.That(restriction.NextPopupTime, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(SComp<DoAfterComponent>(_body).DoAfters.Values.Any(value => !value.Cancelled), Is.False);

            var bottle = SpawnOnMap("DrinkColaBottleFull");
            Assert.That(SHasComp<FitsInDispenserComponent>(bottle), Is.False);
            SEntMan.System<OpenableSystem>().SetOpen(bottle);
            AssertInteraction(bottle, false);
            Assert.That(solutions.TryGetDrawableSolution(bottle, out _, out _), Is.True);
            Assert.That(SEntMan.System<SharedInteractionSystem>().InteractUsing(_body, syringe, bottle, TestMap!.GridCoords), Is.True);
            drawDelay = SComp<DoAfterComponent>(_body).DoAfters.Values.Where(value => !value.Cancelled && !value.Completed)
                .Select(value => value.Args.Delay).DefaultIfEmpty().Max();
        });
        await Pair.RunSeconds((float)drawDelay.TotalSeconds + 0.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(solution.Comp!.Solution.Volume, Is.EqualTo(FixedPoint2.New(5)), "Drawing from a container remains allowed.");
            SetSyringeMode(syringe, InjectorBehavior.Inject);
            Assert.That(SEntMan.System<SharedInteractionSystem>().InteractUsing(_body, syringe, _body, TestMap!.GridCoords), Is.True);
            selfDelay = SComp<DoAfterComponent>(_body).DoAfters.Values.Where(value => !value.Cancelled && !value.Completed)
                .Select(value => value.Args.Delay).DefaultIfEmpty().Max();
        });
        await Pair.RunSeconds((float)selfDelay.TotalSeconds + 0.1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(solution.Comp!.Solution.Volume, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(Hands.TryDrop(_body, syringe), Is.True);
            var pen = SpawnOnMap("EmergencyMedipen");
            Assert.That(Hands.TryPickup(_body, pen), Is.True);
            var injectors = SEntMan.System<InjectorSystem>();
            var dose = injectors.GetSolutionEnt((pen, SComp<InjectorComponent>(pen)))!.Value;
            var before = dose.Comp.Solution.Volume;
            var use = new UseInHandEvent(_body);
            SEntMan.EventBus.RaiseLocalEvent(pen, use);
            Assert.That(use.Handled, Is.True);
            Assert.That(dose.Comp.Solution.Volume, Is.LessThan(before));
        });
    }

    private void SetSyringeMode(EntityUid syringe, InjectorBehavior behavior)
    {
        var injector = SComp<InjectorComponent>(syringe);
        var mode = injector.AllowedModes.Select(id => SProtoMan.Index(id)).Single(mode => mode.Behavior == behavior);
        SEntMan.System<InjectorSystem>().ToggleMode((syringe, injector), _body, mode, popup: false);
    }

    [Test]
    public async Task HardRestrictionsPreventIgnitionFromHandsAndNestedContainers()
    {
        // The tiny generic test grid is below AutomaticAtmosSystem's threshold for adding grid atmos.
        await Server.WaitPost(() => SEntMan.EnsureComponent<GridAtmosphereComponent>(SComp<TransformComponent>(_body).GridUid!.Value));
        await Pair.RunSeconds(1);
        var ban = await CreateBan(BanType.HardPacifism);
        EntityUid welder = default;
        EntityUid target = default;
        await Server.WaitAssertion(() =>
        {
            welder = SpawnOnMap("Welder");
            target = SpawnOnMap("MobHuman");
            Assert.That(Hands.TryPickup(_body, welder), Is.True);
            SEntMan.System<SharedIgnitionSourceSystem>().SetIgnited(welder);
            SEntMan.System<FlammableSystem>().AdjustFireStacks(target, 5);
            var ignite = new InteractUsingEvent(_body, welder, target, TestMap!.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(target, ignite);
            Assert.That(ignite.Handled, Is.True);
            Assert.That(SComp<FlammableComponent>(target).OnFire, Is.False);

            var atmos = SEntMan.System<AtmosphereSystem>();
            var air = atmos.GetTileMixture(welder, true);
            Assert.That(air, Is.Not.Null);
            air!.SetMoles(Gas.Plasma, 10);
            air.SetMoles(Gas.Oxygen, 20);
            air.Temperature = Atmospherics.PlasmaMinimumBurnTemperature + 100;
            var position = SEntMan.System<SharedTransformSystem>().GetGridOrMapTilePosition(welder);
            SEntMan.System<IgnitionSourceSystem>().Update(0);
            var grid = SComp<TransformComponent>(welder).GridUid!.Value;
            Assert.That(atmos.IsHotspotActive(grid, position), Is.False);

            var backpack = SpawnOnMap("ClothingBackpack");
            var container = SEntMan.System<SharedContainerSystem>().EnsureContainer<ContainerSlot>(backpack, "ignition-test");
            Assert.That(SEntMan.System<SharedContainerSystem>().Insert(welder, container), Is.True);
            Assert.That(Hands.TryPickup(_body, backpack), Is.True);
            SEntMan.System<IgnitionSourceSystem>().Update(0);
            Assert.That(atmos.IsHotspotActive(grid, position), Is.False);
            air.Temperature = Atmospherics.T20C;
        });
        await Pardon(ban);
        await Server.WaitAssertion(() =>
        {
            var atmos = SEntMan.System<AtmosphereSystem>();
            Assert.That(SEntMan.System<PunishmentRestrictionChecksSystem>().IsHardRestricted(_body), Is.False);
            var air = atmos.GetTileMixture(welder, true)!;
            air.SetMoles(Gas.Plasma, 10);
            air.SetMoles(Gas.Oxygen, 20);
            air.Temperature = Atmospherics.PlasmaMinimumBurnTemperature + 100;
            var position = SEntMan.System<SharedTransformSystem>().GetGridOrMapTilePosition(welder);
            var grid = SComp<TransformComponent>(welder).GridUid!.Value;
            Assert.That(SHasComp<GridAtmosphereComponent>(grid), Is.True);
            Assert.That(atmos.IsMixtureFuel(air), Is.True);
            Assert.That(atmos.IsMixtureOxidizer(air), Is.True);
            Assert.That(SComp<IgnitionSourceComponent>(welder).Temperature, Is.GreaterThan(Atmospherics.PlasmaMinimumBurnTemperature));
            atmos.HotspotExtinguish(grid, position);
            Assert.That(atmos.IsHotspotActive(grid, position), Is.False);
            SEntMan.System<SharedIgnitionSourceSystem>().SetIgnited(welder);
            SEntMan.System<IgnitionSourceSystem>().Update(0);
            Assert.That(atmos.IsHotspotActive(grid, position), Is.True);
            var ignite = new InteractUsingEvent(_body, welder, target, TestMap!.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(target, ignite);
            Assert.That(SComp<FlammableComponent>(target).OnFire, Is.True);
        });
    }

    [Test]
    public async Task HardRestrictionsRejectSpillVerbsDoAftersAndUnsafeCooking()
    {
        EntityUid bottle = default;
        Entity<SolutionComponent> solution = default!;
        Verb immediate = null!;
        Verb delayed = null!;
        var spillDelay = TimeSpan.Zero;
        await Server.WaitAssertion(() =>
        {
            bottle = SpawnOnMap("DrinkColaBottleFull");
            Assert.That(SHasComp<FitsInDispenserComponent>(bottle), Is.False);
            Assert.That(Hands.TryPickup(_body, bottle), Is.True);
            SEntMan.System<OpenableSystem>().SetOpen(bottle);
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetDrainableSolution(bottle, out var contents, out _), Is.True);
            solution = contents!.Value;
            solutions.SplitSolution(solution, solution.Comp.Solution.Volume - FixedPoint2.New(10));
            var spill = SComp<SpillableComponent>(bottle);
            var caption = Server.Resolve<ILocalizationManager>().GetString("spill-target-verb-get-data-text");
            spill.SpillDelay = null;
            immediate = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(bottle, _body, typeof(Verb)).Single(verb => verb.Text == caption);
            spill.SpillDelay = 10;
            delayed = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(bottle, _body, typeof(Verb)).Single(verb => verb.Text == caption);
            delayed.Act!();
            spillDelay = SComp<DoAfterComponent>(_body).DoAfters.Values.Single(value => !value.Cancelled && !value.Completed).Args.Delay;
        });
        await CreateBan(BanType.HardPacifism);
        await Server.WaitAssertion(() =>
        {
            immediate.Act!();
            delayed.Act!();
            Assert.That(Hands.EnumerateHeld(_body), Does.Contain(bottle));
            AssertInteraction(bottle, false);
            Assert.That(SComp<DoAfterComponent>(_body).DoAfters.Values.Count(value => !value.Cancelled && !value.Completed), Is.EqualTo(1));
            Assert.That(solution.Comp!.Solution.Volume, Is.EqualTo(FixedPoint2.New(10)));
        });
        await Pair.RunSeconds((float)spillDelay.TotalSeconds + 0.1f);
        await Server.WaitAssertion(() => Assert.That(solution.Comp!.Solution.Volume, Is.EqualTo(FixedPoint2.New(10))));

        EntityUid microwave = default;
        await Server.WaitPost(() =>
        {
            microwave = SpawnOnMap("KitchenMicrowave");
            SEntMan.System<PowerReceiverSystem>().SetNeedsPower(microwave, false);
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var cooking = SEntMan.System<MicrowaveSystem>();
            var component = SComp<MicrowaveComponent>(microwave);
            var containers = SEntMan.System<SharedContainerSystem>();
            foreach (var id in new[] { "SheetSteel1", "PowerCellHigh", "OxygenTankFilled", "FlashlightLantern" })
            {
                var item = SpawnOnMap(id);
                if (STryComp<RiggableComponent>(item, out var battery))
                    battery.IsRigged = true;
                if (SEntMan.System<PowerCellSystem>().TryGetBatteryFromSlot(item, out var installed))
                    SComp<RiggableComponent>(installed.Value).IsRigged = true;
                if (STryComp<GasTankComponent>(item, out var gas))
                    gas.Air.SetMoles(Gas.Plasma, 1);
                Assert.That(containers.Insert(item, component.Storage), Is.True);
                cooking.Wzhzhzh(microwave, component, _body);
                Assert.That(SHasComp<ActiveMicrowaveComponent>(microwave), Is.False, id);
                Assert.That(component.Broken, Is.False, id);
                Assert.That(SEntMan.EntityExists(item), Is.True, id);
                Assert.That(containers.Remove(item, component.Storage), Is.True);
                SEntMan.DeleteEntity(item);
            }
            Assert.That(containers.Insert(SpawnOnMap("FoodBurgerPlain"), component.Storage), Is.True);
            cooking.Wzhzhzh(microwave, component, _body);
            Assert.That(SHasComp<ActiveMicrowaveComponent>(microwave), Is.True, "Ordinary food must still cook.");
        });
    }
}
