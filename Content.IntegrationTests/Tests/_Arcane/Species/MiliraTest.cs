using System;
using System.Linq;
using Robust.Client.UserInterface;
using Content.Arcane.Client.Flight;
using Content.Arcane.Client.Humanoid;
using Content.Arcane.Shared.Flight;
using Content.Client.Actions;
using Content.Client.Humanoid;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Body;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Traits;
using Content.Shared.Wieldable;
using Content.Trauma.Common.Carrying;
using Content.Trauma.Common.Heretic;
using Content.Trauma.Server.Heretic.Systems;
using Content.Trauma.Shared.Carrying;
using Content.Trauma.Shared.Heretic.Components.Side;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.IoC;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane.Species;

public sealed class MiliraTest : InteractionTest
{
    protected override string PlayerPrototype => "MobMilira";
    private static readonly ProtoId<SpeciesPrototype> Milira = "Milira";
    private static readonly ProtoId<ReagentPrototype> StimulantsReagent = "Stimulants";
    private static readonly ProtoId<ReagentPrototype> AranespReagent = "Aranesp";
    private static readonly EntProtoId FlightUniform = "ClothingUniformJumpsuitMiliraLight";
    private static readonly EntProtoId FlightArmor = "ClothingOuterArmorMiliraSecShort";
    private static readonly EntProtoId FlightTool = "Crowbar";
    private static readonly EntProtoId FlightSecondTool = "Wrench";
    private static readonly EntProtoId FlightTwoHandedItem = "FireAxe";
    private static readonly EntProtoId FlightHandBlock = "Handcuffs";
    private static readonly EntProtoId FlightPullTarget = "MobHuman";

    [Test]
    public async Task EyeMarkingsAreAvailableInTheProfileEditor()
    {
        await Client.WaitAssertion(() =>
        {
            var manager = Client.ResolveDependency<MarkingManager>();
            const HumanoidVisualLayers eyes = HumanoidVisualLayers.Eyes;
            foreach (var sex in new[] { Sex.Male, Sex.Female })
            {
                var model = new MarkingsViewModel
                {
                    OrganData = manager.GetMarkingData(Milira),
                    OrganProfileData = manager.GetProfileData(Milira, sex, Color.White, Color.Blue),
                };
                model.ValidateMarkings();
                model.GetMarkingCounts("Eyes", eyes, out var required, out var limit, out _);
                Assert.That(required, Is.False);
                Assert.That(limit, Is.EqualTo(4));
                var options = manager.MarkingsByLayerAndGroupAndSex(eyes, model.OrganData["Eyes"].Group, sex);
                Assert.That(options.Keys, Is.SupersetOf(new[]
                {
                    "TattooEyeLeft", "TattooEyeRight", "TattooEyeLeftGlowy", "TattooEyeRightGlowy",
                    "GauzeLefteyePatch", "GauzeRighteyePatch", "GauzeLefteyePad", "GauzeRighteyePad", "GauzeBlindfold",
                }));
                Assert.That(model.TrySelectMarking("Eyes", eyes, "TattooEyeLeft"), Is.True);
                Assert.That(model.TrySelectMarking("Eyes", eyes, "TattooEyeRightGlowy"), Is.True);
                Assert.That(model.TrySelectMarking("Eyes", eyes, "GauzeLefteyePatch"), Is.True);
                model.ValidateMarkings();
                Assert.That(model.SelectedMarkings("Eyes", eyes), Has.Count.EqualTo(3));
            }
        });
    }

    [Test]
    public async Task WingGradientFollowsThePaletteWhenMarkingsAreRebuilt()
    {
        BoxContainer gradient = null!;
        LayerMarkingItem item = null!;
        await Client.WaitPost(() => gradient = new BoxContainer());

        foreach (var sex in new[] { Sex.Female, Sex.Male })
        {
            await Client.WaitAssertion(() =>
            {
                var manager = Client.ResolveDependency<MarkingManager>();
                var model = new MarkingsViewModel
                {
                    OrganData = manager.GetMarkingData(Milira),
                    OrganProfileData = manager.GetProfileData(Milira, sex, Color.White, Color.Blue),
                    WingGradientControls = gradient,
                };
                model.ValidateMarkings();
                var layer = HumanoidVisualLayers.Wings;
                var wings = manager.MarkingsByLayer(layer)["MiliraWings"];
                if (!model.IsMarkingSelected("Wings", layer, wings.ID))
                    Assert.That(model.TrySelectMarking("Wings", layer, wings.ID), Is.True);
                item = new LayerMarkingItem(model, "Wings", layer, wings, true);
                UiMan.WindowRoot.AddChild(item);
            });
            // The input helper clicks the center of the control. Let the new row finish layout first.
            await RunTicks(1);
            var button = item.FindControl<Button>("ColorsButton");
            await Client.WaitAssertion(() =>
            {
                Assert.That(button.VisibleInTree, Is.True);
                Assert.That(button.PixelSize.X, Is.Positive);
            });
            await ClickControl(button);
            await Client.WaitAssertion(() =>
            {
                var palette = item.FindControl<BoxContainer>("ColorsContainer");
                Assert.That(palette.VisibleInTree, Is.True);
                Assert.That(gradient.Parent, Is.SameAs(palette));
                Assert.That(gradient.VisibleInTree, Is.True);
                item.Orphan();
            });
        }
    }

    [Test]
    public async Task LanguageBudgetFollowsSpecies()
    {
        await Server.WaitAssertion(() =>
        {
            ProtoId<TraitPrototype>[] languages = ["SolCommon", "Tradeband", "Freespeak", "Elyran"];
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(Milira);
            foreach (var language in languages)
                profile = profile.WithTraitPreference(language, SProtoMan);

            Assert.That(profile.TraitPreferences, Is.EquivalentTo(languages.Take(3)));
            Assert.That(profile.GetValidTraits(languages, SProtoMan), Is.EqualTo(languages.Take(3)));
            var human = profile.WithSpecies("Human");
            Assert.That(human.TraitPreferences, Has.Count.EqualTo(1));
            Assert.That(human.GetValidTraits(languages, SProtoMan), Is.EqualTo(languages.Take(1)));

            var credited = profile.WithTraitPreference("Foreigner", SProtoMan);
            ProtoId<TraitPrototype>[] affordable = ["SolCommon", "Tradeband", "Freespeak", "Foreigner"];
            Assert.That(credited.WithSpecies("Human").TraitPreferences, Is.EquivalentTo(affordable));
            Assert.That(human.GetValidTraits(languages.Append<ProtoId<TraitPrototype>>("Foreigner"), SProtoMan),
                Is.EquivalentTo(affordable));
        });
    }

    [Test]
    public async Task BodyPatternFollowsMissingAndRestoredOrgans()
    {
        const string torso = "MiliraStarglazer-full_body_starglazer";
        const string leftHand = "MiliraStarglazerLeftHand-full_body_starglazer_l_hand";
        const string rightHand = "MiliraStarglazerRightHand-full_body_starglazer_r_hand";
        const string leftLeg = "MiliraStarglazerLeftLeg-full_body_starglazer_l_leg";
        const string rightLeg = "MiliraStarglazerRightLeg-full_body_starglazer_r_leg";
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedVisualBodySystem>().ApplyMarkings(SPlayer, new()
            {
                ["Torso"] = new()
                {
                    [HumanoidVisualLayers.Special] = [new Marking("MiliraStarglazer", [Color.Blue])],
                },
            });
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            AssertLayer(torso, HumanoidVisualLayers.LLeg, "socks");
            AssertLayer(leftHand, HumanoidVisualLayers.LHand, "gloves");
            AssertLayer(rightHand, HumanoidVisualLayers.RHand, "gloves");
            AssertLayer(leftLeg, HumanoidVisualLayers.LLeg, "socks");
            AssertLayer(rightLeg, HumanoidVisualLayers.RLeg, "socks");
        });

        EntityUid hand = default;
        EntityUid leg = default;
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.System<BodySystem>();
            hand = body.GetOrgan(SPlayer, "HandLeft")!.Value;
            leg = body.GetOrgan(SPlayer, "LegLeft")!.Value;
            Assert.That(body.RemoveOrgan(SPlayer, hand), Is.True);
            Assert.That(body.RemoveOrgan(SPlayer, leg), Is.True);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var sprites = CEntMan.System<SpriteSystem>();
            Assert.That(sprites.LayerMapTryGet(CPlayer, leftHand, out _, false), Is.False);
            Assert.That(sprites.LayerMapTryGet(CPlayer, leftLeg, out _, false), Is.False);
            // The body and the opposite limbs retain the selected pattern and tint.
            AssertLayer(torso, HumanoidVisualLayers.LLeg, "socks");
            AssertLayer(rightHand, HumanoidVisualLayers.RHand, "gloves");
            AssertLayer(rightLeg, HumanoidVisualLayers.RLeg, "socks");
        });

        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.System<BodySystem>();
            Assert.That(body.InsertOrgan(SPlayer, hand), Is.True);
            Assert.That(body.InsertOrgan(SPlayer, leg), Is.True);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            AssertLayer(leftHand, HumanoidVisualLayers.LHand, "gloves");
            AssertLayer(leftLeg, HumanoidVisualLayers.LLeg, "socks");
        });

        void AssertLayer(string key, HumanoidVisualLayers organLayer, string clothingLayer)
        {
            var sprites = CEntMan.System<SpriteSystem>();
            var layer = sprites.LayerMapGet(CPlayer, key);
            Assert.That(layer, Is.GreaterThan(sprites.LayerMapGet(CPlayer, organLayer)));
            Assert.That(layer, Is.LessThan(sprites.LayerMapGet(CPlayer, clothingLayer)));
            Assert.That(((SpriteComponent.Layer) CComp<SpriteComponent>(CPlayer)[layer]).Color, Is.EqualTo(Color.Blue));
        }
    }

    [Test]
    public async Task WingTipsFollowWingPoseIndependentlyOfHair()
    {
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var profile = CComp<HumanoidProfileComponent>(CPlayer);
            profile.Customization = new() { HairGradientEnabled = true };
            CEntMan.System<MarkingGradientSystem>().FrameUpdate(0f);
            Assert.That(ClientWingLayers().Any(l => l.ShaderPrototype?.Id == "ArcaneMiliraWingTips"), Is.False);
        });
        await Server.WaitPost(() =>
        {
            var profile = SComp<HumanoidProfileComponent>(SPlayer);
            profile.Customization = new() { WingTipsEnabled = true, WingTipColor = Color.Blue };
            SEntMan.Dirty(SPlayer, profile);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(CComp<HumanoidProfileComponent>(CPlayer).Customization.WingTipColor, Is.EqualTo(Color.Blue));
            var folded = ClientWingLayers().Single(l => l.State.Name == "milira_wings");
            Assert.That(folded.ShaderPrototype?.Id, Is.EqualTo("ArcaneMiliraWingTips"));
            Assert.That(folded.ActualRsi?.Path, Is.EqualTo(new ResPath("/Textures/_Arcane/Mobs/Species/Milira/wings_tips.rsi")));
        });
        await TriggerGroundWings();
        await AwaitDoAfters();
        await AssertClientGroundWings();
        await Client.WaitAssertion(() =>
        {
            var main = ClientWingLayers().Single(l => l.State.Name == "milira_wings_idle");
            Assert.That(main.ShaderPrototype?.Id, Is.EqualTo("ArcaneMiliraWingTips"));
            Assert.That(main.ActualRsi?.Path, Is.EqualTo(new ResPath("/Textures/_Arcane/Mobs/Species/Milira/wings_open_tips.rsi")));
            var profile = CComp<HumanoidProfileComponent>(CPlayer);
            profile.Customization = new() { HairGradientEnabled = true, WingTipsEnabled = true };
            CEntMan.System<MarkingGradientSystem>().FrameUpdate(0f);
            Assert.That(main.ShaderPrototype?.Id, Is.EqualTo("ArcaneMiliraWingTips"));
            profile.Customization = new() { HairGradientEnabled = true };
            CEntMan.System<MarkingGradientSystem>().FrameUpdate(0f);
            Assert.That(main.ShaderPrototype?.Id, Is.Not.EqualTo("ArcaneMiliraWingTips"));
            Assert.That(main.ActualRsi?.Path, Is.EqualTo(new ResPath("/Textures/_Arcane/Mobs/Species/Milira/wings_open.rsi")));
        });
    }

    [Test]
    public async Task FlightActionOpensBothWingLayersAndLandingRestoresThem()
    {
        await RunUntilSynced();
        foreach (var drainRate in new[] { 3.25f, 12.5f })
        {
            await Server.WaitPost(() =>
            {
                var flight = SComp<FlightComponent>(SPlayer);
                flight.StaminaDrainRate = drainRate;
                SEntMan.Dirty(SPlayer, flight);
            });
            await TriggerFlight();
            await AssertClientWingTransition("unfold");
            await AwaitDoAfters();
            await RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SComp<FlightComponent>(SPlayer).On, Is.True);
                var flight = SComp<FlightComponent>(SPlayer);
                Assert.That(SComp<StaminaComponent>(SPlayer).ActiveDrains[flight.StaminaDrainKey].DrainRate,
                    Is.EqualTo(drainRate));
                AssertWingMarkings("MiliraWingsOpen");
                Assert.That(HandSys.EnumerateHeld(SPlayer), Is.Empty);
            });
            await AssertClientWingAnimation(true);
            await TriggerFlight();
            await RunUntilSynced();
            await AwaitClientWingPose(MiliraWingPose.Folded);
            await Client.WaitAssertion(() =>
            {
                Assert.That(CComp<FlightComponent>(CPlayer).MiliraLanding, Is.EqualTo(MiliraLanding.Voluntary));
                AssertTransition("land");
                var animation = CEntMan.System<MiliraWingAnimationSystem>();
                // Landing starts at the current wingbeat, so its remaining duration varies.
                for (var frame = 0; frame < 15 && ClientWingLayers()[0].State.Name.Contains("_land"); frame++)
                    animation.FrameUpdate(0.05f);
                AssertTransition("fold");
            });
            await AssertLanded();
        }
    }

    [Test]
    public async Task TakeoffQueuedDuringWingOpeningReusesTheOpeningDelay()
    {
        await TriggerGroundWings();
        var opening = ActiveDoAfters.Single();
        await AssertClientWingTransition("unfold");
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FlightComponent>(SPlayer).On, Is.False);
            Assert.That(SComp<StaminaComponent>(SPlayer).ActiveDrains.ContainsKey("flight"), Is.False);
        });

        await TriggerFlight();
        Assert.That(ActiveDoAfters.Single().Id, Is.EqualTo(opening.Id));
        Assert.That(ActiveDoAfters.Single().StartTime, Is.EqualTo(opening.StartTime));

        await AwaitDoAfters();
        await RunUntilSynced();
        await Server.WaitAssertion(() => Assert.That(SComp<FlightComponent>(SPlayer).On, Is.True));
        await AssertClientWingAnimation(true);
        await TriggerFlight();
        await AssertClientGroundWings();
        await TriggerGroundWings();
        await AssertLanded();
    }

    [Test]
    public async Task FlightCanSteerWhenSwitchingFromSprintToWalk()
    {
        await TriggerFlight();
        await AwaitDoAfters();

        var sprintSpeed = 0f;
        await Server.WaitAssertion(() =>
        {
            var speed = SComp<MovementSpeedModifierComponent>(SPlayer);
            Assert.That(speed.LimitWeightlessInputAcceleration, Is.True);
            sprintSpeed = speed.WeightlessSprintSpeed;

            // Start the tick with sprint momentum north, then request walking east.
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(SPlayer, Vector2.UnitY * sprintSpeed);
            var controller = SEntMan.System<SharedMoverController>();
            var input = SComp<InputMoverComponent>(SPlayer);
            controller.SetSprinting((SPlayer, input), 0, true);
            controller.SetVelocityDirection((SPlayer, input), Direction.East, 0, true);
        });
        await RunTicks(1);

        await Server.WaitAssertion(() =>
        {
            var velocity = SComp<PhysicsComponent>(SPlayer).LinearVelocity;
            Assert.That(velocity.X, Is.GreaterThan(0f), "Sideways input should turn the flight path immediately.");
            Assert.That(velocity.Y, Is.GreaterThan(SComp<MovementSpeedModifierComponent>(SPlayer).WeightlessWalkSpeed),
                "Lowering the limit must not discard the existing momentum.");
            Assert.That(velocity.Length(), Is.LessThanOrEqualTo(sprintSpeed + 0.0001f));
        });
    }

    [Test]
    public async Task FlightDrainTracksOccupiedHandsAndIgnoresTechnicalBlocks()
    {
        EntityUid tool = default;
        EntityUid other = default;
        EntityUid axe = default;
        EntityUid cuffs = default;
        EntityUid pulled = default;
        await Server.WaitAssertion(() =>
        {
            tool = SSpawnAtPosition(FlightTool.Id, MapData.GridCoords);
            other = SSpawnAtPosition(FlightSecondTool.Id, MapData.GridCoords);
            axe = SSpawnAtPosition(FlightTwoHandedItem.Id, MapData.GridCoords);
            cuffs = SSpawnAtPosition(FlightHandBlock.Id, MapData.GridCoords);
            pulled = SSpawnAtPosition(FlightPullTarget.Id, MapData.GridCoords);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, tool), Is.True);
        });

        await TriggerFlight();
        await AwaitDoAfters();

        await AssertFlightDrainForHands(1);
        await Server.WaitAssertion(() => HandSys.SwapHands(SPlayer));
        await AssertFlightDrainForHands(1);
        await Server.WaitAssertion(() => Assert.That(HandSys.TryPickupAnyHand(SPlayer, other), Is.True));
        await AssertFlightDrainForHands(2);

        const string extraHand = "flight_test_extra_hand";
        await Server.WaitAssertion(() =>
        {
            HandSys.AddHand(SPlayer, extraHand, HandLocation.Middle);
            Assert.That(HandSys.TryPickup(SPlayer, axe, extraHand), Is.True);
        });
        await AssertFlightDrainForHands(2);
        await Server.WaitAssertion(() => HandSys.RemoveHand(SPlayer, extraHand));
        await AssertFlightDrainForHands(2);

        var clothing = 1f;
        await Server.WaitAssertion(() =>
        {
            var inventory = SEntMan.System<InventorySystem>();
            var uniform = SSpawnAtPosition(FlightUniform.Id, MapData.GridCoords);
            var armor = SSpawnAtPosition(FlightArmor.Id, MapData.GridCoords);
            Assert.That(inventory.TryEquip(SPlayer, uniform, "jumpsuit"), Is.True);
            Assert.That(inventory.TryEquip(SPlayer, armor, "outerClothing"), Is.True);
            var uniformDiscount = SComp<FlightClothingModifierComponent>(uniform).StaminaDrainModifier;
            var armorDiscount = SComp<FlightClothingModifierComponent>(armor).StaminaDrainModifier;
            Assert.That(uniformDiscount, Is.LessThan(1f));
            Assert.That(armorDiscount, Is.LessThan(1f));
            clothing = MathF.Min(uniformDiscount, armorDiscount);
        });
        await AssertFlightDrainForHands(2, clothing);
        await Server.WaitAssertion(() => Assert.That(HandSys.TryDrop(SPlayer, tool), Is.True));
        await AssertFlightDrainForHands(1, clothing);
        await Server.WaitAssertion(() => Assert.That(HandSys.TryDrop(SPlayer, other), Is.True));
        await AssertFlightDrainForHands(0, clothing);

        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, axe), Is.True);
            Assert.That(SEntMan.System<SharedWieldableSystem>().TryWield(axe, SPlayer), Is.True);
        });
        await AssertFlightDrainForHands(2, clothing);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.TryDrop(SPlayer, axe), Is.True);
        });
        await AssertFlightDrainForHands(0, clothing);

        await Server.WaitAssertion(() =>
        {
            var pulling = SEntMan.System<PullingSystem>();
            Assert.That(pulling.TryStartPull(SPlayer, pulled), Is.True);
        });
        await AssertFlightDrainForHands(1, clothing);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<PullingSystem>().TryStopPull(pulled, SComp<PullableComponent>(pulled), SPlayer), Is.True));
        await AssertFlightDrainForHands(0, clothing);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<CarryingSystem>().TryCarry(SPlayer, pulled), Is.True));
        await AssertFlightDrainForHands(2, clothing);
        await Server.WaitAssertion(() =>
            SEntMan.System<CarryingSystem>().DropCarried(SPlayer, pulled));
        await AssertFlightDrainForHands(0, clothing);

        await Server.WaitAssertion(() =>
        {
            // A restraint's virtual hand block is not a carried load.
            var virtuals = SEntMan.System<SharedVirtualItemSystem>();
            Assert.That(virtuals.TrySpawnVirtualItemInHand(cuffs, SPlayer), Is.True);
            Assert.That(virtuals.TrySpawnVirtualItemInHand(SPlayer, SPlayer), Is.True);
        });
        await AssertFlightDrainForHands(0, clothing);
    }

    [Test]
    public async Task FlightDrainTracksRelayedPullAndCarryTargets()
    {
        EntityUid target = default;
        EntityUid proxy = default;
        await Server.WaitAssertion(() =>
        {
            target = SSpawnAtPosition(FlightPullTarget.Id, MapData.GridCoords);
            SEntMan.EnsureComponent<ShadowCloakedComponent>(target);
            var cloak = SEntMan.System<ShadowCloakSystem>().GetShadowCloakEntity(target);
            Assert.That(cloak, Is.Not.Null);
            proxy = cloak!.Value.Owner;
            var relay = SComp<TargetInteractionRelayComponent>(proxy);
            Assert.That(relay.RelayEntity, Is.EqualTo(target));
            Assert.That(relay.RelayPulls, Is.True);
        });

        await TriggerFlight();
        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<PullingSystem>().TryStartPull(SPlayer, target), Is.True);
            Assert.That(SComp<PullerComponent>(SPlayer).Pulling, Is.EqualTo(target));
            Assert.That(HandSys.EnumerateHeld(SPlayer).Select(held => SComp<VirtualItemComponent>(held).BlockingEntity),
                Is.EqualTo(new[] { proxy }));
        });
        await AssertFlightDrainForHands(1);

        async Task SetRelay(bool enabled, EntityUid? relayTarget)
        {
            await Server.WaitAssertion(() =>
            {
                var relay = SComp<TargetInteractionRelayComponent>(proxy);
                relay.RelayPulls = enabled;
                relay.RelayEntity = relayTarget;
                SEntMan.Dirty(proxy, relay);
            });
        }

        await SetRelay(false, target);
        await AssertFlightDrainForHands(0);
        await SetRelay(true, null);
        await AssertFlightDrainForHands(0);
        await SetRelay(true, SPlayer);
        await AssertFlightDrainForHands(0);
        await SetRelay(true, target);
        await AssertFlightDrainForHands(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<PullingSystem>().TryStopPull(target, SComp<PullableComponent>(target), SPlayer), Is.True);
            Assert.That(SComp<PullerComponent>(SPlayer).Pulling, Is.Null);
        });
        await AssertFlightDrainForHands(0);

        // A relayed virtual item can remain after a raw-target release; clear it before the carry scenario.
        await Server.WaitAssertion(() => SEntMan.System<SharedVirtualItemSystem>().DeleteInHandsMatching(SPlayer, proxy));
        await RunTicks(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.EnumerateHeld(SPlayer), Is.Empty);
            Assert.That(SEntMan.System<CarryingSystem>().TryCarry(SPlayer, target), Is.True);
            Assert.That(SComp<CarryingComponent>(SPlayer).Carried, Is.EqualTo(target));
            Assert.That(HandSys.EnumerateHeld(SPlayer).Select(held => SComp<VirtualItemComponent>(held).BlockingEntity),
                Is.EqualTo(new[] { proxy, proxy }));
        });
        await AssertFlightDrainForHands(2);
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<CarryingSystem>().DropCarried(SPlayer, target);
            Assert.That(SEntMan.HasComponent<CarryingComponent>(SPlayer), Is.False);
        });
        await AssertFlightDrainForHands(0);
        await Server.WaitAssertion(() => SEntMan.System<SharedVirtualItemSystem>().DeleteInHandsMatching(SPlayer, proxy));
        await RunTicks(2);
    }

    [Test]
    public async Task MiliraSecurityVestsAreRestrictedOnlyInStartingLoadouts()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var (roleId, groupId) in new[]
                     {
                         ("JobSecurityOfficer", "SecurityOuterClothing"),
                         ("JobSecurityCadet", "SecurityOuterClothing"),
                         ("JobBrigmedic", "BrigmedicOuterClothing"),
                     })
            {
                var group = ProtoMan.Index<LoadoutGroupPrototype>(groupId);
                foreach (var species in new[] { "Milira", "Human", "Harpy" })
                {
                    var profile = HumanoidCharacterProfile.DefaultWithSpecies(species);

                    foreach (var vestId in new[] { "MiliraSecArmorShort", "MiliraSecArmorLong" })
                    {
                        var loadout = profile.GetLoadoutOrDefault(roleId, ServerSession, profile.Species, SEntMan, ProtoMan);
                        ProtoId<LoadoutPrototype> vest = vestId;
                        Assert.That(group.Loadouts, Does.Contain(vest));
                        loadout.SelectedLoadouts[groupId] = [new Loadout { Prototype = vest }];
                        // Validate a real saved selection, including a forged selection by a non-Milira.
                        loadout.EnsureValid(profile, ServerSession!, IoCManager.Instance!);
                        var hasVest = loadout.SelectedLoadouts.TryGetValue(groupId, out var selected)
                            && selected.Any(choice => choice.Prototype == vest);
                        Assert.That(hasVest, Is.EqualTo(species == Milira.Id),
                            $"{roleId}: {species} selecting {vestId}");
                    }
                }
            }

            // The existing specialized security uniforms are not changed by this option.
            foreach (var groupId in new[] { "HeadofSecurityOuterClothing", "WardenOuterClothing", "DetectiveOuterClothing" })
            {
                var group = ProtoMan.Index<LoadoutGroupPrototype>(groupId);
                Assert.That(group.Loadouts, Does.Not.Contain(new ProtoId<LoadoutPrototype>("MiliraSecArmorShort")));
                Assert.That(group.Loadouts, Does.Not.Contain(new ProtoId<LoadoutPrototype>("MiliraSecArmorLong")));
            }

            // The same armor remains wearable once a round has started.
            var human = SSpawnAtPosition("MobHuman", MapData.GridCoords);
            var inventory = SEntMan.System<InventorySystem>();
            foreach (var vest in new[] { "ClothingOuterArmorMiliraSecShort", "ClothingOuterArmorMiliraSecLong" })
            {
                var item = SSpawnAtPosition(vest, MapData.GridCoords);
                Assert.That(inventory.TryEquip(human, item, "outerClothing"), Is.True);
                Assert.That(inventory.TryUnequip(human, "outerClothing", out _), Is.True);
            }
        });
    }

    [Test]
    public async Task MiliraClothingStillImprovesCompatibleFlight()
    {
        await RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(CEntMan.HasComponent<MiliraFlightClothingFitComponent>(CPlayer), Is.True));
        await TriggerFlight();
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
                AssertFlight(modifier.StaminaDrainModifier, modifier.SpeedModifier);
                Assert.That(inventory.TryUnequip(SPlayer, slot, out _), Is.True);
                AssertFlight(1f, 1f);
            }

            var ordinary = SSpawnAtPosition("ClothingUniformJumpsuitColorGrey", MapData.GridCoords);
            var tailoredVest = SSpawnAtPosition(FlightArmor.Id, MapData.GridCoords);
            var vestModifier = SComp<FlightClothingModifierComponent>(tailoredVest);
            vestModifier.StaminaDrainModifier = 0.8f;
            vestModifier.SpeedModifier = 1.15f;
            SEntMan.Dirty(tailoredVest, vestModifier);
            Assert.That(SEntMan.HasComponent<FlightClothingModifierComponent>(ordinary), Is.False);
            Assert.That(inventory.TryEquip(SPlayer, ordinary, "jumpsuit"), Is.True);
            AssertFlight(1f, 1f);
            Assert.That(inventory.TryEquip(SPlayer, tailoredVest, "outerClothing"), Is.True);
            AssertFlight(vestModifier.StaminaDrainModifier, vestModifier.SpeedModifier);
            Assert.That(inventory.TryUnequip(SPlayer, "outerClothing", out _), Is.True);
            Assert.That(inventory.TryUnequip(SPlayer, "jumpsuit", out _), Is.True);

            // Controlled unequal discounts prove the stronger one wins, without stacking.
            var uniform = SSpawnAtPosition(FlightUniform.Id, MapData.GridCoords);
            var armor = SSpawnAtPosition(FlightArmor.Id, MapData.GridCoords);
            var uniformModifier = SComp<FlightClothingModifierComponent>(uniform);
            var armorModifier = SComp<FlightClothingModifierComponent>(armor);
            uniformModifier.StaminaDrainModifier = 0.8f;
            armorModifier.StaminaDrainModifier = 0.6f;
            uniformModifier.SpeedModifier = 1.15f;
            armorModifier.SpeedModifier = 1.15f;
            SEntMan.Dirty(uniform, uniformModifier);
            SEntMan.Dirty(armor, armorModifier);
            Assert.That(inventory.TryEquip(SPlayer, uniform, "jumpsuit"), Is.True);
            Assert.That(inventory.TryEquip(SPlayer, armor, "outerClothing"), Is.True);
            AssertFlight(MathF.Min(uniformModifier.StaminaDrainModifier, armorModifier.StaminaDrainModifier),
                uniformModifier.SpeedModifier * armorModifier.SpeedModifier);
            Assert.That(inventory.TryUnequip(SPlayer, "outerClothing", out _), Is.True);
            AssertFlight(uniformModifier.StaminaDrainModifier, uniformModifier.SpeedModifier);
            Assert.That(inventory.TryUnequip(SPlayer, "jumpsuit", out _), Is.True);
            AssertFlight(1f, 1f);
        });
    }

    [Test]
    public async Task FlightKeepsMovementPenaltiesFromHeavyClothing()
    {
        await TriggerFlight();
        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            var movement = SComp<MovementSpeedModifierComponent>(SPlayer);
            Assert.That(movement.ApplyGroundSpeedPenaltiesInWeightlessness, Is.True);
            var unarmoredSpeed = movement.WeightlessSprintSpeed;
            var suit = SSpawnAtPosition("ClothingOuterSuitBomb", MapData.GridCoords);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryEquip(SPlayer, suit, "outerClothing", force: false), Is.True);
            Assert.That(movement.SprintSpeedModifier, Is.LessThan(1f));
            Assert.That(movement.WeightlessSprintSpeed, Is.EqualTo(unarmoredSpeed * movement.SprintSpeedModifier).Within(0.001f));
            Assert.That(inventory.TryUnequip(SPlayer, "outerClothing", out _), Is.True);
            Assert.That(movement.WeightlessSprintSpeed, Is.EqualTo(unarmoredSpeed).Within(0.001f));
        });
    }

    [Test]
    public async Task CancellingGroundOpeningClearsQueuedTakeoff()
    {
        await TriggerGroundWings();
        await TriggerFlight();
        await CancelDoAfters();
        await RunSeconds(1.25f);
        await RunUntilSynced();
        await AssertLanded();

        await TriggerFlight();
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
        await AwaitDoAfters();
        await RunUntilSynced();
        await Server.WaitAssertion(() => Assert.That(SComp<FlightComponent>(SPlayer).On, Is.True));
        await TriggerFlight();
        await AssertLanded();
    }

    [Test]
    public async Task ActiveMagbootsPreventFlightAndEndItWhenSwitchedOn()
    {
        await AddGravity();
        EntityUid boots = default;
        await Server.WaitAssertion(() =>
        {
            boots = SSpawnAtPosition("ClothingShoesBootsMag", MapData.GridCoords);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, boots, "shoes"), Is.True);
            Assert.That(SEntMan.System<ItemToggleSystem>().TrySetActive(boots, true, SPlayer), Is.True);
        });
        await TriggerFlight();
        Assert.That(ActiveDoAfters, Is.Empty);
        await AssertLanded();

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<ItemToggleSystem>().TrySetActive(boots, false, SPlayer), Is.True));
        await TriggerFlight();
        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FlightComponent>(SPlayer).On, Is.True);
            Assert.That(SEntMan.System<ItemToggleSystem>().TrySetActive(boots, true, SPlayer), Is.True);
        });
        await RunTicks(2);
        await RunUntilSynced();
        await AssertLanded();
    }

    [Test]
    public async Task RemovingAndReinsertingWingsStopsFlightAndRestoresAction()
    {
        var clothing = 1f;
        await Server.WaitAssertion(() =>
        {
            var uniform = SSpawnAtPosition(FlightUniform.Id, MapData.GridCoords);
            clothing = SComp<FlightClothingModifierComponent>(uniform).StaminaDrainModifier;
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, uniform, "jumpsuit"), Is.True);
        });
        await TriggerFlight();
        await AwaitDoAfters();
        await AssertFlightDrainForHands(0, clothing);
        EntityUid wings = default;
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.System<BodySystem>();
            wings = body.GetOrgan(SPlayer, "Wings")!.Value;
            Assert.That(body.RemoveOrgan(SPlayer, wings), Is.True);
            Assert.That(SEntMan.HasComponent<FlightComponent>(SPlayer), Is.False);
            Assert.That(SComp<StaminaComponent>(SPlayer).ActiveDrains.ContainsKey("flight"), Is.False);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(ClientWingLayers(), Is.Empty));
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.EnumerateHeld(SPlayer), Is.Empty);
            var markings = SComp<VisualOrganMarkingsComponent>(wings).Markings.Values.SelectMany(list => list);
            Assert.That(markings.Single(marking => !marking.IsChildMarking).MarkingId.Id, Is.EqualTo("MiliraWings"));
            Assert.That(SEntMan.System<BodySystem>().InsertOrgan(SPlayer, wings), Is.True);
            Assert.That(SComp<FlightComponent>(SPlayer).ToggleActionEntity, Is.Not.Null);
            AssertWingMarkings("MiliraWings");
        });
        await RunUntilSynced();
        await TriggerFlight();
        await AwaitDoAfters();
        await RunUntilSynced();
        await AssertFlightDrainForHands(0, clothing);
        await AssertClientWingAnimation(true);
    }

    [Test]
    public async Task StimulantsCannotSustainInfiniteFlight()
    {
        await Server.WaitAssertion(() =>
        {
            var bloodstream = SEntMan.System<BloodstreamSystem>();
            var solution = new Solution();
            solution.AddReagent(StimulantsReagent, 15);
            solution.AddReagent(AranespReagent, 15);
            Assert.That(bloodstream.TryAddToBloodstream(SPlayer, solution), Is.True);
        });

        await TriggerFlight();
        await AwaitDoAfters();
        await RunSeconds(4f);

        var midFlightStamina = 0f;
        await Server.WaitAssertion(() =>
        {
            var stamina = SComp<StaminaComponent>(SPlayer);
            midFlightStamina = stamina.StaminaDamage;
            Assert.That(SComp<FlightComponent>(SPlayer).On, Is.True);
            Assert.That(midFlightStamina, Is.GreaterThan(20f));
        });

        await RunSeconds(24f);
        await RunUntilSynced();

        await Server.WaitAssertion(() =>
        {
            var flight = SComp<FlightComponent>(SPlayer);
            Assert.That(flight.On, Is.False);
            Assert.That(SComp<StaminaComponent>(SPlayer).ActiveDrains.ContainsKey("flight"), Is.False);
        });
    }

    private async Task AssertFlightDrainForHands(int occupiedHands, float clothing = 1f)
    {
        await RunTicks(2);
        await Server.WaitAssertion(() =>
        {
            var flight = SComp<FlightComponent>(SPlayer);
            Assert.That(flight.On, Is.True);
            Assert.That(flight.StaminaDrainRate, Is.GreaterThan(0f));
            Assert.That(flight.StaminaDrainPerOccupiedHand, Is.GreaterThan(0f));
            Assert.That(SComp<StaminaComponent>(SPlayer).ActiveDrains[flight.StaminaDrainKey].DrainRate,
                Is.EqualTo((flight.StaminaDrainRate + occupiedHands * flight.StaminaDrainPerOccupiedHand) * clothing).Within(0.001f));
        });
    }

    private async Task TriggerGroundWings()
    {
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var actions = CEntMan.System<ActionsSystem>();
            var matches = actions.GetActions(CPlayer)
                .Where(action => CComp<MetaDataComponent>(action.Owner).EntityPrototype?.ID == "ActionToggleMiliraWings")
                .ToArray();
            Assert.That(matches, Has.Length.EqualTo(1), "Expected one ground wing action");
            actions.TriggerAction(matches[0]);
        });
        await RunUntilSynced();
    }

    private async Task AssertClientGroundWings()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FlightComponent>(SPlayer).On, Is.False);
            Assert.That(SComp<StaminaComponent>(SPlayer).ActiveDrains.ContainsKey("flight"), Is.False);
            AssertWingMarkings("MiliraWingsOpen");
        });
        await AwaitClientWingPose(MiliraWingPose.Open);
        await Client.WaitAssertion(() =>
        {
            CEntMan.System<MiliraWingAnimationSystem>().FrameUpdate(0.75f);
            var wings = ClientWingLayers();
            Assert.That(wings.Select(layer => layer.State.Name),
                Is.EquivalentTo(new[] { "milira_wings_idle", "milira_wings_idle_behind" }));
            Assert.That(wings.Select(layer => layer.AutoAnimated), Is.All.True);

            var sprites = CEntMan.System<SpriteSystem>();
            foreach (var layer in wings)
            {
                Assert.That(layer.ActualState?.IsAnimated, Is.True, $"{layer.State.Name} is static");
                var frame = layer.AnimationFrame;
                // The headless client has no renderer to queue the sprite. Cross just one frame boundary.
                sprites.ForceUpdate(CPlayer);
                sprites.FrameUpdate(layer.AnimationTimeLeft + layer.ActualState!.GetDelays().Min() / 2f);
                Assert.That(layer.AnimationFrame, Is.Not.EqualTo(frame), $"{layer.State.Name} did not advance");
            }
        });
    }

    private async Task TriggerFlight()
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
    }

    private async Task AssertLanded()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<FlightComponent>(SPlayer).On, Is.False);
            Assert.That(SComp<StaminaComponent>(SPlayer).ActiveDrains.ContainsKey("flight"), Is.False);
            Assert.That(HandSys.EnumerateHeld(SPlayer), Is.Empty);
            AssertWingMarkings("MiliraWings");
        });
        await AwaitClientWingPose(MiliraWingPose.Folded);
        await AssertClientWingAnimation(false);
    }

    private void AssertWingMarkings(string expected)
    {
        var wings = SEntMan.System<BodySystem>().GetOrgan(SPlayer, "Wings")!.Value;
        var markings = SComp<VisualOrganMarkingsComponent>(wings).Markings.Values.SelectMany(list => list).ToArray();
        Assert.That(markings.Single(marking => !marking.IsChildMarking).MarkingId.Id, Is.EqualTo(expected));
        Assert.That(markings.Single(marking => marking.IsChildMarking).MarkingId.Id, Is.EqualTo(expected + "Behind"));
    }

    private SpriteComponent.Layer[] ClientWingLayers() =>
        CComp<SpriteComponent>(CPlayer).LayerData
            .Where(layer => layer.State.Name?.StartsWith("milira_wings", System.StringComparison.Ordinal) == true)
            .ToArray();

    private async Task AwaitClientWingPose(MiliraWingPose expectedPose)
    {
        // Action processing and the next PVS snapshot need not share a tick.
        for (var i = 0; i < 12; i++)
        {
            var pose = MiliraWingPose.Folded;
            await Client.WaitPost(() => pose = CComp<FlightComponent>(CPlayer).MiliraWingPose);
            if (pose == expectedPose)
                break;
            await RunTicks(1);
        }

        await RunUntilSynced();
        await Client.WaitAssertion(() =>
            Assert.That(CComp<FlightComponent>(CPlayer).MiliraWingPose, Is.EqualTo(expectedPose)));
    }

    private async Task AssertClientWingTransition(string transition)
    {
        await AwaitClientWingPose(MiliraWingPose.Opening);
        await Client.WaitAssertion(() => AssertTransition(transition));
    }

    private void AssertTransition(string transition)
    {
        var wings = ClientWingLayers();
        Assert.Multiple(() =>
        {
            Assert.That(wings.Select(layer => layer.AutoAnimated), Is.All.False);
            Assert.That(wings.Select(layer => layer.ActualState?.DelayCount), Is.All.GreaterThan(1));
            Assert.That(wings.Select(layer => layer.State.Name), Is.EquivalentTo(new[]
            {
                $"milira_wings_{transition}",
                $"milira_wings_{transition}_behind",
            }));
        });
    }

    private async Task AssertClientWingAnimation(bool flying)
    {
        await AwaitClientWingPose(flying ? MiliraWingPose.Flying : MiliraWingPose.Folded);
        await Client.WaitAssertion(() =>
        {
            CEntMan.System<MiliraWingAnimationSystem>().FrameUpdate(1.3f);
            var wings = ClientWingLayers();
            Assert.That(wings.Select(layer => layer.State.Name),
                Is.EquivalentTo(new[] { "milira_wings", "milira_wings_behind" }));
            var sheet = new ResPath(flying
                ? "/Textures/_Arcane/Mobs/Species/Milira/wings_open.rsi"
                : "/Textures/_Arcane/Mobs/Species/Milira/wings.rsi");
            Assert.That(wings.Select(layer => layer.ActualRsi?.Path), Is.All.EqualTo(sheet));
            Assert.That(wings.Select(layer => layer.Shader), Is.All.Null);
        });
    }
}
