using System.Linq;
using Content.Arcane.Shared.Power;
using Content.Client.Weapons.Ranged.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ManualBatteryRechargeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          parent: BaseItem
          id: TestManualBatteryRechargeSingle
          components:
          - type: Battery
            maxCharge: 100
            startingCharge: 0
          - type: Appearance
          - type: BatteryVisuals
          - type: ManualBatteryRecharge
            chargeFractionPerCycle: 0.5
            duration: 0.25
            breakOnMove: false
            breakOnDamage: false

        - type: entity
          parent: TestManualBatteryRechargeSingle
          id: TestManualBatteryRechargeRepeat
          components:
          - type: ManualBatteryRecharge
            chargeFractionPerCycle: 0.25
            repeatUntilFull: true

        - type: entity
          parent: TestManualBatteryRechargeSingle
          id: TestManualBatteryRechargeInterruptible
          components:
          - type: ManualBatteryRecharge
            breakOnMove: true
            breakOnDamage: true

        - type: entity
          parent: TestManualBatteryRechargeSingle
          id: TestManualBatteryRechargeWieldable
          components:
          - type: Wieldable
            unwieldOnUse: false

        - type: entity
          parent: BaseItem
          id: TestManualBatteryRechargeSlotted
          components:
          - type: PowerCellSlot
            cellSlotId: test_power_cell_slot
          - type: ContainerContainer
            containers:
              test_power_cell_slot: !type:ContainerSlot
          - type: ItemSlots
            slots:
              test_power_cell_slot:
                name: power-cell-slot-component-slot-name-default
          - type: Appearance
          - type: BatteryVisuals
          - type: ManualBatteryRecharge
            chargePerCycle: 30
            duration: 0.25
        """;

    [Test]
    public async Task SingleFractionalCycleIgnoresConfiguredMovementAndDamage()
    {
        var net = await PlaceInHands("TestManualBatteryRechargeSingle");
        var item = ToServer(net);
        await Server.WaitAssertion(() =>
        {
            StartCycle(item);
            var active = ActiveDoAfters.Single();
            Assert.That(active.Args.Delay, Is.EqualTo(TimeSpan.FromSeconds(0.25)));
            Assert.That(active.Args.BreakOnMove, Is.False);
            Assert.That(active.Args.BreakOnDamage, Is.False);
            MovePlayer();
            DamagePlayer();
        });

        await Advance(0.08);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(item, 0);
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
        });

        await Advance(0.35);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(item, 50);
            Assert.That(ActiveDoAfters, Is.Empty);
            StartCycle(item);
        });

        await Advance(0.35);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(item, 100);
            Assert.That(ActiveDoAfters, Is.Empty);
            Assert.That(SEntMan.System<SharedAppearanceSystem>()
                .TryGetData<BatteryState>(item, BatteryVisuals.State, out var state), Is.True);
            Assert.That(state, Is.EqualTo(BatteryState.Full));

            // A full battery must not queue another action or gain charge.
            Assert.That(InteractSys.UseInHandInteraction(SPlayer, item), Is.True);
            Assert.That(ActiveDoAfters, Is.Empty);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var clientItem = ToClient(net);
            Assert.That(CEntMan.System<SharedBatterySystem>().GetCharge(clientItem).Charge, Is.EqualTo(100).Within(1e-4));
            Assert.That(CEntMan.System<SharedAppearanceSystem>()
                .TryGetData<BatteryState>(clientItem, BatteryVisuals.State, out var state), Is.True);
            Assert.That(state, Is.EqualTo(BatteryState.Full));
        });
    }

    [Test]
    public async Task RepeatStopsAtFullAndSecondUseCancelsWithoutParallelCycles()
    {
        var item = ToServer(await PlaceInHands("TestManualBatteryRechargeRepeat"));
        await Server.WaitAssertion(() => StartCycle(item));

        await Advance(0.32);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(item, 25);
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));

            Assert.That(InteractSys.UseInHandInteraction(SPlayer, item), Is.True);
            Assert.That(ActiveDoAfters, Is.Empty);
        });

        await Advance(0.6);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(item, 25);
            StartCycle(item);
        });

        await Advance(1);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(item, 100);
            Assert.That(ActiveDoAfters, Is.Empty);
        });
    }

    [Test]
    public async Task WieldingConsumesFirstUseAndRechargeGetsSecondUse()
    {
        var item = ToServer(await PlaceInHands("TestManualBatteryRechargeWieldable"));
        await Server.WaitAssertion(() =>
        {
            Assert.That(InteractSys.UseInHandInteraction(SPlayer, item), Is.True);
            Assert.That(SEntMan.GetComponent<WieldableComponent>(item).Wielded, Is.True);
            AssertCharge(item, 0);
            Assert.That(ActiveDoAfters, Is.Empty);
            StartCycle(item);
        });
        await Advance(0.35);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(item, 50);
            Assert.That(SEntMan.GetComponent<WieldableComponent>(item).Wielded, Is.True);
            Assert.That(ActiveDoAfters, Is.Empty);
        });
    }

    [Test]
    public async Task MovementDamageDropAndHandChangeCancelAnInterruptibleCycle()
    {
        var item = ToServer(await PlaceInHands("TestManualBatteryRechargeInterruptible"));
        await Server.WaitAssertion(() =>
        {
            StartCycle(item);
            MovePlayer();
        });
        await Advance(0.35);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(item, 0);
            StartCycle(item);
            DamagePlayer();
        });
        await Advance(0.35);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(item, 0);
            StartCycle(item);
            Assert.That(HandSys.TryDrop(SPlayer, item, checkActionBlocker: false), Is.True);
        });
        await Advance(0.35);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(item, 0);

            // The production handler rejects a use raised for an item that is not held.
            Assert.That(InteractSys.UseInHandInteraction(SPlayer, item), Is.True);
            Assert.That(ActiveDoAfters, Is.Empty);

            Assert.That(HandSys.TryPickup(SPlayer, item, Hands!.ActiveHandId!, false, false, false, Hands), Is.True);
            StartCycle(item);
            Assert.That(HandSys.TrySetActiveHand(SPlayer, Hands.ActiveHandId == "left" ? "right" : "left"), Is.True);
        });
        await Advance(0.35);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(item, 0);
            Assert.That(ActiveDoAfters, Is.Empty);
        });
    }

    [Test]
    public async Task SlottedBatteryUsesAbsoluteAmountAndCannotChargeAReplacement()
    {
        var item = ToServer(await PlaceInHands("TestManualBatteryRechargeSlotted"));
        EntityUid first = default;
        EntityUid second = default;
        const string slot = "test_power_cell_slot";

        await Server.WaitAssertion(() =>
        {
            var slots = SEntMan.System<ItemSlotsSystem>();
            var batteries = SEntMan.System<SharedBatterySystem>();
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            first = SEntMan.SpawnAtPosition("PowerCellSmall", coords);
            second = SEntMan.SpawnAtPosition("PowerCellSmall", coords);
            foreach (var cell in new[] { first, second })
            {
                batteries.SetMaxCharge(cell, 40);
                batteries.SetCharge(cell, 0);
            }

            // No cell means no action.
            Assert.That(InteractSys.UseInHandInteraction(SPlayer, item), Is.True);
            Assert.That(ActiveDoAfters, Is.Empty);

            Assert.That(slots.TryInsert(item, slot, first, user: null), Is.True);
            StartCycle(item);
            Assert.That(slots.TryEject(item, slot, null, out _), Is.True);
            Assert.That(ActiveDoAfters, Is.Empty);
            Assert.That(slots.TryInsert(item, slot, second, user: null), Is.True);
        });
        await Advance(0.35);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(first, 0);
            AssertCharge(second, 0);
            Assert.That(ActiveDoAfters, Is.Empty);
            StartCycle(item);
        });
        await Advance(0.35);
        await Server.WaitAssertion(() =>
        {
            AssertCharge(second, 30);
            StartCycle(item);
        });
        await Advance(0.35);
        await Server.WaitAssertion(() =>
        {
            // Fixed increments are clamped at the actual cell's capacity.
            AssertCharge(first, 0);
            AssertCharge(second, 40);
            Assert.That(ActiveDoAfters, Is.Empty);
            Assert.That(SEntMan.System<SharedAppearanceSystem>()
                .TryGetData<BatteryState>(item, BatteryVisuals.State, out var state), Is.True);
            Assert.That(state, Is.EqualTo(BatteryState.Full));

            // Supplying both amount modes must not allow an ambiguous recharge.
            SEntMan.System<SharedBatterySystem>().SetCharge(second, 0);
            SEntMan.GetComponent<ManualBatteryRechargeComponent>(item).ChargeFractionPerCycle = 0.5f;
            Assert.That(InteractSys.UseInHandInteraction(SPlayer, item), Is.True);
            Assert.That(ActiveDoAfters, Is.Empty);
            AssertCharge(second, 0);
        });
    }

    [TestCase("WeaponLaserMusket", 1, 2.0, false)]
    [TestCase("WeaponLaserMusketSyndicate", 8, 1.5, true)]
    public async Task ProductionMusketRechargeUpdatesAmmoAndSprites(string prototype, int capacity, double duration, bool repeat)
    {
        var net = await PlaceInHands(prototype);
        var item = ToServer(net);
        var cycles = repeat ? 4 : 2;
        await Server.WaitAssertion(() =>
        {
            AssertAmmoAppearance(SEntMan, item, capacity, capacity);
            SEntMan.System<SharedBatterySystem>().SetCharge(item, 0);
            AssertAmmoAppearance(SEntMan, item, 0, capacity);

            if (!repeat)
            {
                // The actual ordinary prototype must wield before the first charging cycle.
                Assert.That(InteractSys.UseInHandInteraction(SPlayer, item), Is.True);
                Assert.That(SEntMan.GetComponent<WieldableComponent>(item).Wielded, Is.True);
                Assert.That(ActiveDoAfters, Is.Empty);
            }
        });
        await AssertMusketClientVisuals(net, 0, capacity, 0, !repeat);
        await Server.WaitAssertion(() => StartCycle(item));

        for (var cycle = 1; cycle <= cycles; cycle++)
        {
            var remaining = 0d;
            await Server.WaitAssertion(() =>
            {
                var active = ActiveDoAfters.Single();
                Assert.That(active.Args.Delay, Is.EqualTo(TimeSpan.FromSeconds(duration)));
                Assert.That(active.Args.BreakOnMove, Is.False);
                Assert.That(active.Args.BreakOnDamage, Is.False);
                remaining = (active.StartTime + active.Args.Delay - SGameTiming.CurTime).TotalSeconds;
            });
            await Advance(remaining);

            var count = repeat ? cycle * 2 : cycle / 2;
            // Native RoundToLevels maps ordinary 0/1 to 0/4, and 2/4/6/8 of 8 to 1/2/3/4.
            var step = repeat ? cycle : count * 4;
            await Server.WaitAssertion(() =>
            {
                AssertCharge(item, cycle * 50);
                AssertAmmoAppearance(SEntMan, item, count, capacity);
                Assert.That(ActiveDoAfters.Count(), Is.EqualTo(repeat && cycle < cycles ? 1 : 0));
            });
            await AssertMusketClientVisuals(net, count, capacity, step, !repeat);

            if (!repeat && cycle < cycles)
                await Server.WaitAssertion(() => StartCycle(item));
        }
        await Server.WaitAssertion(() =>
        {
            Assert.That(InteractSys.UseInHandInteraction(SPlayer, item), Is.True);
            Assert.That(ActiveDoAfters, Is.Empty);
        });
    }

    private static void AssertAmmoAppearance(IEntityManager entities, EntityUid item, int count, int capacity)
    {
        var provider = entities.GetComponent<BatteryAmmoProviderComponent>(item);
        Assert.That(provider.Shots, Is.EqualTo(count));
        Assert.That(provider.Capacity, Is.EqualTo(capacity));
        var appearance = entities.System<SharedAppearanceSystem>();
        Assert.That(appearance.TryGetData<int>(item, AmmoVisuals.AmmoCount, out var actual), Is.True);
        Assert.That(actual, Is.EqualTo(count));
        Assert.That(appearance.TryGetData<int>(item, AmmoVisuals.AmmoMax, out var maximum), Is.True);
        Assert.That(maximum, Is.EqualTo(capacity));
    }

    private async Task AssertMusketClientVisuals(NetEntity net, int count, int capacity, int step, bool heldCharge)
    {
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var item = ToClient(net);
            AssertAmmoAppearance(CEntMan, item, count, capacity);
            // Appearance visuals are applied on the client frame, not the simulation tick.
            CEntMan.System<AppearanceSystem>().FrameUpdate(0f);
            var sprites = CEntMan.System<SpriteSystem>();
            var sprite = CEntMan.GetComponent<SpriteComponent>(item);
            Assert.That(sprites.LayerMapTryGet((item, sprite), GunVisualLayers.MagUnshaded, out var index, false), Is.True);
            Assert.That(sprites.LayerGetRsiState((item, sprite), index).Name, Is.EqualTo($"mag-unshaded-{step}"));
            Assert.That(sprites.IsVisible((SpriteComponent.Layer) sprite[index]), Is.True);

            var hands = CEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryGetHand(CPlayer, hands.GetActiveHand(CPlayer), out var hand), Is.True);
            var side = hand!.Value.Location.ToString().ToLowerInvariant();
            var playerSprite = CEntMan.GetComponent<SpriteComponent>(CPlayer);
            var key = $"inhand-{side}-arcane-charge";
            Assert.That(sprites.LayerMapTryGet((CPlayer, playerSprite), key, out index, false), Is.EqualTo(heldCharge));
            if (heldCharge)
            {
                Assert.That(sprites.LayerGetRsiState((CPlayer, playerSprite), index).Name,
                    Is.EqualTo($"mag-unshaded-{step}-inhand-{side}"));
                Assert.That(sprites.IsVisible((SpriteComponent.Layer) playerSprite[index]), Is.True);
            }
        });
    }

    private void StartCycle(EntityUid item)
    {
        Assert.That(InteractSys.UseInHandInteraction(SPlayer, item), Is.True);
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
    }

    private void AssertCharge(EntityUid item, float expected)
    {
        var charge = SEntMan.System<SharedBatterySystem>().GetCharge(item).Charge;
        Assert.That(charge, Is.EqualTo(expected).Within(1e-4));
    }

    private void MovePlayer()
    {
        SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer,
            SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(0.4f, 0)));
    }

    private void DamagePlayer()
    {
        Assert.That(SEntMan.System<DamageableSystem>().TryChangeDamage(SPlayer,
            new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } },
            ignoreResistances: true, interruptsDoAfters: true, canMiss: false), Is.True);
    }

    private async Task Advance(double seconds)
    {
        var ticks = 0;
        await Server.WaitAssertion(() => ticks = (int) Math.Ceiling(seconds / SGameTiming.TickPeriod.TotalSeconds) + 1);
        await RunTicks(ticks);
    }
}
