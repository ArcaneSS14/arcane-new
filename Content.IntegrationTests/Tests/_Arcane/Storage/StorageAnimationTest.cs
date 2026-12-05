using Content.Arcane.Client.Storage;
using Content.Client.Storage.Visualizers;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Storage.EntitySystems;
using Content.Shared.SprayPainter.Prototypes;
using Robust.Client.GameObjects;
using System.Numerics;
using Robust.Shared.Timing;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;
using Content.Shared.Labels;
using Robust.Client.Graphics;
using Content.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Client.ComponentTrees;
using Robust.Shared.Physics;
using Content.Shared.Storage.Components;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane.Storage;

public sealed class StorageAnimationTest : InteractionTest
{
    private static readonly ProtoId<ShaderPrototype> OutlineShader = "SelectionOutlineInrange";

    [Test]
    public async Task ClosingRetainsVisibleContentsAndReleasesCopies()
    {
        // One pooled fixture exercises the real server close and replicated client path,
        // including wall offsets, two leaves and lids, without a per-prototype test startup.
        foreach (var prototype in new[] { "TestAnimatedCloset", "TestAnimatedWallCloset", "TestAnimatedDoubleGunSafe", "TestAnimatedCrate" })
        {
            await SetTile(Plating, TargetCoords, MapData.Grid);
            await SpawnTarget(prototype);
            await Pair.RunUntilSynced();
            await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
            await RunSeconds(1.2f);
            var item = await Spawn("Crowbar", TargetCoords);
            var hidden = await Spawn("Screwdriver", TargetCoords);
            NetCoordinates entranceCoordinates = default;
            await Server.WaitPost(() =>
            {
                var transforms = SEntMan.System<SharedTransformSystem>();
                var storage = STarget!.Value;
                var entrance = new EntityCoordinates(storage, SEntMan.GetComponent<EntityStorageComponent>(storage).EnteringOffset);
                var looseCoordinates = transforms.ToCoordinates(SEntMan.GetComponent<TransformComponent>(storage).ParentUid,
                    transforms.ToMapCoordinates(entrance));
                entranceCoordinates = SEntMan.GetNetCoordinates(looseCoordinates);
                transforms.SetCoordinates(ToServer(item), looseCoordinates);
                transforms.SetCoordinates(ToServer(hidden), looseCoordinates);
                transforms.SetLocalRotationNoLerp(ToServer(item), Angle.FromDegrees(73));
            });
            // Wall storage collects in front of the wall. Keep that tile inside the test
            // grid, rather than leaving grid-parented items outside its broadphase bounds.
            await SetTile(Plating, entranceCoordinates, MapData.Grid);
            await Pair.RunUntilSynced();
            EntityCoordinates original = default;
            Angle originalRotation = default;
            await CheckContents(() =>
            {
                var uid = ToClient(item);
                var transforms = CEntMan.System<SharedTransformSystem>();
                original = transforms.ToCoordinates(CTarget!.Value, transforms.GetMapCoordinates(uid));
                originalRotation = transforms.GetWorldRotation(uid) - transforms.GetWorldRotation(CTarget.Value);
                CEntMan.System<SpriteSystem>().SetVisible(ToClient(hidden), false);
            });
            await CheckContents(() =>
            {
                SEntMan.System<EntityStorageSystem>().CloseStorage(STarget!.Value);
                var storage = SEntMan.GetComponent<EntityStorageComponent>(STarget.Value);
                var contents = storage.Contents;
                Assert.That(contents.Contains(ToServer(item)), Is.True,
                    $"{prototype}: containment must be immediate; item={SEntMan.GetComponent<TransformComponent>(ToServer(item)).Coordinates}, entrance={storage.EnteringOffset}, maxSize={storage.MaxSize}.");
                Assert.That(contents.Contains(ToServer(hidden)), Is.True,
                    "The negative visual case must be an accepted item, not a failed insertion.");
            }, server: true);
            await RunSeconds(0.15f);
            EntityUid copy = default;
            await CheckContents(() =>
            {
                var animation = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value);
                Assert.That(animation.Active && !animation.Open, Is.True, prototype);
                Assert.That(animation.ClosingContents, Does.ContainKey(ToClient(item)), prototype);
                Assert.That(animation.ClosingContents, Does.Not.ContainKey(ToClient(hidden)),
                    "An invisible item must not acquire a visible closing copy.");
                copy = animation.ClosingContents[ToClient(item)];
                var xform = CEntMan.GetComponent<TransformComponent>(copy);
                Assert.That(xform.Coordinates.Position, Is.EqualTo(original.Position));
                Assert.That(xform.LocalRotation.Theta, Is.EqualTo(originalRotation.Theta).Within(0.001));
                var sprites = CEntMan.System<SpriteSystem>();
                Assert.That(CEntMan.GetComponent<SpriteComponent>(copy).Visible, Is.True);
                Assert.That(sprites.HasPostShader(copy, "arcane-storage-contents"), Is.True);
                Assert.That(sprites.HasPostShader(copy, ContentPostShaderIds.InteractionOutline), Is.False);
                var copied = CEntMan.GetComponent<SpriteComponent>(copy);
                var door = CEntMan.GetComponent<SpriteComponent>(animation.Door!.Value);
                Assert.That(copied.DrawDepth, Is.LessThan(door.DrawDepth), "Contents must remain behind the moving door or lid.");
                Assert.That(copied.DrawDepth, Is.GreaterThan(CEntMan.GetComponent<SpriteComponent>(CTarget.Value).DrawDepth));
                Assert.That(CEntMan.System<Content.Client.Storage.Systems.EntityStorageSystem>().CanInsert(copy, CTarget.Value), Is.False,
                    "A cosmetic copy must not be picked up by predicted storage gameplay.");
            });

            // Reversing a close must immediately relinquish the retained image to the real entity.
            await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
            await RunSeconds(0.2f);
            await CheckContents(() =>
            {
                Assert.That(CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value).ClosingContents, Is.Empty);
                Assert.That(CEntMan.Deleted(copy), Is.True);
            });
            await RunSeconds(1.1f);
            await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().CloseStorage(STarget!.Value));
            await RunSeconds(0.15f);
            await CheckContents(() =>
            {
                var animation = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value);
                Assert.That(animation.ClosingContents, Does.ContainKey(ToClient(item)));
                copy = animation.ClosingContents[ToClient(item)];
            });
            if (prototype == "TestAnimatedCrate")
            {
                await Delete(Target!.Value);
                await RunSeconds(0.1f);
                await CheckContents(() => Assert.That(CEntMan.Deleted(copy), Is.True,
                    "Deleting storage during a close must also release its contents copies."));
                continue;
            }
            await RunSeconds(1.2f);
            await CheckContents(() =>
            {
                Assert.That(CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value).ClosingContents, Is.Empty);
                Assert.That(CEntMan.Deleted(copy), Is.True);
            });
            await Delete(Target!.Value);
        }
    }

    private async Task CheckContents(Action assertion, bool server = false)
    {
        // Surface failures in NUnit's context rather than allowing teardown warnings to mask them.
        try
        {
            if (server)
                await Server.WaitAssertion(assertion);
            else
                await Client.WaitAssertion(assertion);
        }
        catch (Exception error)
        {
            Assert.Fail(error.ToString());
        }
    }

    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  parent: ClosetMaintenance
  id: TestAnimatedCloset
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: LockerSteel
  id: TestAnimatedLocker
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: WardrobeChapelFilled
  id: TestAnimatedChapel
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: ClosetWall
  id: TestAnimatedWallCloset
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: CrateGenericSteel
  id: TestAnimatedCrate
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: CratePirateChest
  id: TestAnimatedPirate
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: CrateToyBox
  id: TestAnimatedToy
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: CrateFunBingleLoot
  id: TestAnimatedBingle
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: CrateWeb
  id: TestAnimatedWeb
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: CrateTrashCart
  id: TestAnimatedTrash
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: CrateLockBoxEngineering
  id: TestAnimatedLockBox
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: LavalandCrateNecropolis
  id: TestAnimatedNecropolis
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: GunSafe
  id: TestAnimatedDoubleGunSafe
  components:
  - type: StorageAnimationVisuals
    duration: 1

- type: entity
  parent: LockerDetective
  id: TestAnimatedDoubleDetective
  components:
  - type: StorageAnimationVisuals
    duration: 1
""";

    [Test]
    public async Task TemporaryPartsDoNotInheritHoverOutlines()
    {
        foreach (var prototype in new[] { "TestAnimatedCloset", "TestAnimatedCrate", "TestAnimatedDoubleGunSafe", "TestAnimatedLockBox", "TestAnimatedNecropolis" })
        {
            await SpawnTarget(prototype);
            await Pair.RunUntilSynced();
            await Client.WaitPost(() =>
            {
                var sprites = CEntMan.System<SpriteSystem>();
                var shader = CProtoMan.Index(OutlineShader).Instance();
                sprites.SetPostShader(CTarget!.Value, new SpriteComponent.PostShaderArgs(ContentPostShaderIds.InteractionOutline, shader));
                sprites.SetPostShader(CTarget.Value, new SpriteComponent.PostShaderArgs("test-storage-effect", shader));
            });
            await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
            await RunSeconds(0.2f);
            await Client.WaitAssertion(() =>
            {
                var uid = CTarget!.Value;
                var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid);
                var sprites = CEntMan.System<SpriteSystem>();
                Assert.That(comp.Active, Is.True, prototype);
                Assert.That(sprites.HasPostShader(uid, ContentPostShaderIds.InteractionOutline), Is.True,
                    "The hovered storage must keep its normal outline.");
                foreach (var part in new[] { comp.Door, comp.RightDoor, comp.FixedOverlay })
                {
                    if (part is not { } entity)
                        continue;
                    Assert.That(sprites.HasPostShader(entity, ContentPostShaderIds.InteractionOutline), Is.False,
                        "Temporary parts must not outline internal seams or retain a stale hover highlight.");
                    Assert.That(sprites.HasPostShader(entity, "test-storage-effect"), Is.True,
                        "Removing hover must preserve unrelated visual effects.");
                }
            });
            await Delete(Target!.Value);
        }
    }

    [Test]
    public async Task ReversalCompletionAndDeletionDoNotLeaveDetachedDoors()
    {
        foreach (var prototype in new[] { "TestAnimatedCloset", "TestAnimatedLocker", "TestAnimatedChapel", "TestAnimatedWallCloset", "TestAnimatedCrate",
                     "TestAnimatedPirate", "TestAnimatedToy", "TestAnimatedBingle", "TestAnimatedWeb", "TestAnimatedTrash", "TestAnimatedLockBox" })
        {
            await SpawnTarget(prototype);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value);
                Assert.That(comp.AppearanceInitialized, Is.True, prototype);
                Assert.That(comp.Door, Is.Null, "Initial appearance must not animate.");
            });

            await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
            await RunSeconds(0.4f);
            EntityUid door = default;
            await Client.WaitAssertion(() =>
            {
                var uid = CTarget!.Value;
                var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid);
                Assert.That(comp.Active, Is.True, prototype);
                Assert.That(comp.Door, Is.Not.Null);
                door = comp.Door!.Value;
                Assert.That(CEntMan.GetComponent<TransformComponent>(door).ParentUid, Is.EqualTo(uid));
                var sprite = CEntMan.GetComponent<SpriteComponent>(door);
                Assert.That(sprite.Visible, Is.True);
                Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer((door, sprite), comp.DoorLayer, out var doorLayer, false), Is.True);
                var transform = doorLayer!.LocalMatrix * sprite.LocalMatrix;
                Assert.That(comp.Lid ? transform.M22 : transform.M11, Is.LessThan(0.95f), "The door must actually move.");
                var owner = CEntMan.GetComponent<SpriteComponent>(uid);
                var hinge = Vector2.Transform(comp.ResolvedHinge, transform);
                Assert.That(Vector2.Distance(hinge, comp.ResolvedHinge + owner.Offset), Is.LessThan(0.001f), "The hinge must stay fixed.");
                Assert.That(sprite[comp.DoorLayer].RsiState.ToString(), Is.EqualTo(comp.ClosedState));
                if (!comp.Lid)
                    Assert.That(sprite.DrawDepth, Is.EqualTo((int) DrawDepth.OverMobs));
                else
                    Assert.That(sprite.DrawDepth, Is.GreaterThan(owner.DrawDepth), "The lid must stay above the crate body.");

                var phase = comp.Phase;
                var tick = CGameTiming.CurTick;
                try
                {
                    CGameTiming.CurTick = new GameTick(tick.Value - 10);
                    CEntMan.System<StorageAnimationSystem>().FrameUpdate(0.01f);
                    Assert.That(comp.Phase, Is.GreaterThan(phase), "A clock correction must not rewind the animation.");
                }
                finally
                {
                    CGameTiming.CurTick = tick;
                }
            });

            await RunSeconds(0.4f);
            await Client.WaitAssertion(() =>
            {
                var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value);
                var sprite = CEntMan.GetComponent<SpriteComponent>(door);
                Assert.That(sprite[comp.DoorLayer].RsiState.ToString(), Is.EqualTo(comp.OpenState));
                if (!comp.Lid)
                    Assert.That(sprite.DrawDepth, Is.EqualTo((int) DrawDepth.BelowMobs));
            });

            await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().CloseStorage(STarget!.Value));
            await RunSeconds(0.05f);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value);
                Assert.That(comp.Open, Is.False, prototype);
                Assert.That(comp.Door, Is.EqualTo(door), "Reversal must reuse the moving door.");
            });

            await RunSeconds(1.1f);
            await Client.WaitAssertion(() =>
            {
                var uid = CTarget!.Value;
                var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid);
                var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
                var index = CEntMan.System<SpriteSystem>().LayerMapGet(uid, StorageVisualLayers.Door);
                Assert.That(comp.Door, Is.Null);
                Assert.That(CEntMan.Deleted(door), Is.True);
                Assert.That(sprite[index].Visible, Is.True, "Completion must restore the ordinary door.");
            });

            await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
            await RunSeconds(0.1f);
            await Client.WaitAssertion(() =>
            {
                var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value);
                Assert.That(comp.Door, Is.Not.Null);
                door = comp.Door!.Value;
            });
            await Delete(Target!.Value);
            await RunSeconds(0.1f);
            await Client.WaitAssertion(() => Assert.That(CEntMan.Deleted(door), Is.True));
        }
    }

    [Test]
    public async Task SupportedArtAndExceptionsAreSelectedByTheirActualAppearance()
    {
        var supported = new[]
        {
            "ClosetTool", "ClosetEmergency", "LockerCaptain",
            "WardrobeRobotics", "WardrobeChapelFilled", "LockerNanorep",
            "ClosetWallEmergency", "LockerWallMedical", "LockerWallSyndicate",
            "CrateFreezer", "CrateEngineeringSecure", "CrateAtmosphericsSecure",
            "CrateWooden", "CrateWeaponSecure", "CrateRobotics",
            "CrateRoboticsSecure", "CrateAtmospherics", "CrateCargo",
            "CrateDeForest", "CrateFreezerDonk", "CrateGolden",
            "CrateFreezerKitchen", "CrateLavender", "CrateMedicalAlt",
            "CrateMining", "CrateNakamura", "CratePink",
            "CrateRobust", "CrateSELF", "CrateSilver",
            "CrateAnimalRightsConsortiumSecure", "CrateBitrunSecure", "CrateCargoSecure",
            "CrateCybersunDawnSecure", "CrateCybersunDuskSecure", "CrateCybersunNightSecure",
            "CrateCybersunNoonSecure", "CrateFreezerDonkSecure", "CrateGorlexSecure",
            "CrateGorlexWeaponSecure", "CrateInterdyneSecure", "CrateFreezerInterdyneSecure",
            "CrateFreezerKitchenSecure", "CrateMI13Secure", "CrateMiningSecure",
            "CrateRadiationSecure", "CrateSELFSecure", "CrateTigerSecure",
            "CrateWaffleSecure", "CrateInteQ", "CrateInteQSecure",
            "CrateGenericSteel", "CrateHydroponics", "CrateMedical",
            "CrateRadiation", "CrateInternals", "CrateElectrical",
            "CrateEngineering", "CrateScience", "CrateSurgery",
            "CrateSecgear", "CrateMedicalSecure", "CrateChemistrySecure",
            "CratePrivateSecure", "CrateScienceSecure", "CratePlasma",
            "CrateSecure", "CrateHydroSecure", "CrateCommandSecure",
            "CrateSyndicateSecure", "CrateSyndicate",
            "CratePirateChest", "CrateToyBox", "CrateFunBingleLoot", "CrateWeb", "CrateTrashCart",
            "LavalandCrateNecropolis", "CrateLockBoxEngineering", "CrateLockBoxMedical", "CrateLockBoxScience", "CrateLockBoxSecurity", "CrateLockBoxService",
            "GunSafe", "GunSafeEmptyBlue", "GunSafeEmptyRed", "LockerDetective", "LockerBooze",
        };
        var exceptions = new[]
        {
            "CratePlastic", "CrateLivestock", "CrateRodentCage", "CrateCoffin",
            "CrateTrashCartJani",
        };
        foreach (var prototypes in new[] { supported, exceptions })
        foreach (var prototype in prototypes)
        {
            await SpawnTarget(prototype);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var animated = CEntMan.TryGetComponent<StorageAnimationVisualsComponent>(CTarget!.Value, out var comp)
                               && comp.AppearanceInitialized;
                var sprite = CEntMan.GetComponent<SpriteComponent>(CTarget!.Value);
                var visuals = CEntMan.GetComponent<EntityStorageVisualsComponent>(CTarget!.Value);
                Assert.That(animated, Is.EqualTo(prototypes == supported),
                    $"{prototype}: {sprite.BaseRSI?.Path}, {visuals.StateDoorOpen}");
            });
            await Delete(Target!.Value);
        }
    }

    [Test]
    public async Task CompositeArtKeepsTheBodyStationaryAndCleansUpBothParts()
    {
        foreach (var prototype in new[] { "TestAnimatedLockBox", "TestAnimatedNecropolis" })
        {
            await SpawnTarget(prototype);
            await Pair.RunUntilSynced();
            await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
            await RunSeconds(0.4f);
            EntityUid fixedPart = default;
            await Client.WaitAssertion(() =>
            {
                var uid = CTarget!.Value;
                var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid);
                Assert.That(comp.FixedOverlay, Is.Not.Null, prototype);
                fixedPart = comp.FixedOverlay!.Value;
                var body = CEntMan.GetComponent<SpriteComponent>(fixedPart);
                var owner = CEntMan.GetComponent<SpriteComponent>(uid);
                Assert.That(body.LocalMatrix, Is.EqualTo(owner.LocalMatrix), "The body must not move with the lid.");
                var moving = CEntMan.GetComponent<SpriteComponent>(comp.Door!.Value);
                Assert.That(moving.DrawDepth, Is.GreaterThan(body.DrawDepth),
                    "The lid must stay above the stationary part as its bounds change.");
                if (comp.BodyCutoff > 0)
                {
                    Assert.That(owner[comp.HiddenBaseLayer!.Value].Visible, Is.False);
                    Assert.That(moving[comp.DoorLayer].Texture!.Height, Is.EqualTo(comp.BodyCutoff));
                }
                else
                {
                    var sprites = CEntMan.System<SpriteSystem>();
                    var front = sprites.LayerMapGet(uid, "lid_overlay");
                    var back = sprites.LayerMapGet(uid, "open_overlay");
                    Assert.That(owner[front].Visible || owner[back].Visible, Is.False);
                    Assert.That(moving[front].Visible, Is.True);
                    Assert.That(moving[back].Visible, Is.False);
                    Assert.That(body[front].Texture!.Height, Is.EqualTo(48 - comp.OverlayCutoff));
                    Assert.That(moving[front].Color, Is.EqualTo(owner[front].Color));
                }
            });
            await RunSeconds(0.4f);
            await Client.WaitAssertion(() =>
            {
                var uid = CTarget!.Value;
                var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid);
                var moving = CEntMan.GetComponent<SpriteComponent>(comp.Door!.Value);
                if (comp.BodyCutoff > 0)
                    Assert.That(moving[comp.DoorLayer].Texture, Is.SameAs(comp.BackTexture));
                else
                {
                    var sprites = CEntMan.System<SpriteSystem>();
                    Assert.That(moving[sprites.LayerMapGet(uid, "lid_overlay")].Visible, Is.False);
                    Assert.That(moving[sprites.LayerMapGet(uid, "open_overlay")].Visible, Is.True);
                }
            });
            await RunSeconds(0.4f);
            await Client.WaitAssertion(() => Assert.That(CEntMan.Deleted(fixedPart), Is.True));
            await Delete(Target!.Value);
        }
    }

    [TestCase("TestAnimatedCrate")]
    [TestCase("TestAnimatedNecropolis")]
    public async Task ReversingLidUpdatesItsRenderBounds(string prototype)
    {
        await SpawnTarget(prototype);
        await Pair.RunUntilSynced();
        await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
        await RunSeconds(0.4f);
        await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().CloseStorage(STarget!.Value));
        await RunSeconds(0.05f);
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value);
            Assert.That(comp.Active && !comp.Open, Is.True);
            Assert.That(comp.Phase, Is.GreaterThan(0.2f));
            var door = comp.Door!.Value;
            var sprite = CEntMan.GetComponent<SpriteComponent>(door);
            var tree = CEntMan.System<SpriteTreeSystem>();
            tree.UpdateTreePositions();
            CEntMan.System<StorageAnimationSystem>().FrameUpdate((comp.Phase - 0.1f) * (float) comp.Duration.TotalSeconds);
            tree.UpdateTreePositions();

            var transforms = CEntMan.System<SharedTransformSystem>();
            var (position, rotation) = transforms.GetWorldPositionRotation(door);
            var bounds = CEntMan.System<SpriteSystem>().CalculateBounds((door, sprite), position, rotation, Angle.Zero).CalcBoundingBox();
            var probe = Box2.CenteredAround(new Vector2(bounds.Center.X, bounds.Top - 0.02f), new Vector2(0.01f));
            Assert.That(sprite.TreeUid, Is.Not.Null);
            var treeUid = sprite.TreeUid!.Value;
            var localProbe = transforms.GetInvWorldMatrix(treeUid).TransformBox(probe);
            var matches = new HashSet<EntityUid>();
            CEntMan.GetComponent<SpriteTreeComponent>(treeUid).Tree.QueryAabb(ref matches,
                static (ref HashSet<EntityUid> result, in ComponentTreeEntry<SpriteComponent> entry) =>
                {
                    result.Add(entry.Uid);
                    return true;
                }, localProbe, true);
            Assert.That(matches, Does.Contain(door),
                "The expanding lid must remain discoverable near its new edge for viewport culling.");
        });
        await Delete(Target!.Value);
    }

    [TestCase("TestAnimatedWallCloset")]
    [TestCase("TestAnimatedDoubleGunSafe")]
    public async Task ChangingOwnerTransformKeepsTheHingesAttached(string prototype)
    {
        await SpawnTarget(prototype);
        await Pair.RunUntilSynced();
        await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
        await RunSeconds(0.3f);
        for (var i = 0; i < 2; i++)
        {
            await Client.WaitAssertion(() =>
            {
                var uid = CTarget!.Value;
                var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid);
                var sprites = CEntMan.System<SpriteSystem>();
                var owner = CEntMan.GetComponent<SpriteComponent>(uid);
                sprites.SetScale((uid, owner), new Vector2(0.8f, 1.2f));
                sprites.SetRotation((uid, owner), new Angle(0.35));
                sprites.SetOffset((uid, owner), new Vector2(0.125f, 0.25f));
                CEntMan.System<StorageAnimationSystem>().FrameUpdate(0f);

                var left = CEntMan.GetComponent<SpriteComponent>(comp.Door!.Value);
                var halfOffset = comp.DoubleDoors ? new Vector2(0.25f, 0) : Vector2.Zero;
                Assert.That(sprites.TryGetLayer((comp.Door.Value, left), comp.DoorLayer, out var leftLayer, false), Is.True);
                var leftTransform = leftLayer!.LocalMatrix * left.LocalMatrix;
                Assert.That(Vector2.Distance(Vector2.Transform(comp.ResolvedHinge + halfOffset, leftTransform),
                    Vector2.Transform(comp.ResolvedHinge, owner.LocalMatrix)), Is.LessThan(0.001f));
                if (comp.RightDoor is { } rightDoor)
                {
                    var right = CEntMan.GetComponent<SpriteComponent>(rightDoor);
                    Assert.That(sprites.TryGetLayer((rightDoor, right), comp.DoorLayer, out var rightLayer, false), Is.True);
                    var rightTransform = rightLayer!.LocalMatrix * right.LocalMatrix;
                    Assert.That(Vector2.Distance(Vector2.Transform(comp.RightHinge - halfOffset, rightTransform),
                        Vector2.Transform(comp.RightHinge, owner.LocalMatrix)), Is.LessThan(0.001f));
                }
            });
            // Exercise both the outside and inside artwork with the transformed owner.
            await RunSeconds(0.4f);
        }
        await Delete(Target!.Value);
    }

    [TestCase("TestAnimatedDoubleGunSafe")]
    [TestCase("TestAnimatedDoubleDetective")]
    public async Task DoubleDoorsSwingApartAndReverseTogether(string prototype)
    {
        await SpawnTarget(prototype);
        await Pair.RunUntilSynced();
        await Server.WaitPost(() =>
        {
            SEntMan.System<SharedAppearanceSystem>().SetData(STarget!.Value, PaperLabelVisuals.HasLabel, true);
            SEntMan.System<EntityStorageSystem>().OpenStorage(STarget.Value);
        });
        await RunSeconds(0.4f);
        EntityUid left = default;
        EntityUid right = default;
        await Client.WaitAssertion(() =>
        {
            var uid = CTarget!.Value;
            var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid);
            Assert.That(comp.DoubleDoors, Is.True);
            Assert.That(comp.Door, Is.Not.Null);
            Assert.That(comp.RightDoor, Is.Not.Null);
            left = comp.Door!.Value;
            right = comp.RightDoor!.Value;
            Assert.That(CEntMan.GetComponent<TransformComponent>(right).ParentUid, Is.EqualTo(uid));
            var sprites = CEntMan.System<SpriteSystem>();
            var owner = CEntMan.GetComponent<SpriteComponent>(uid);
            var leftSprite = CEntMan.GetComponent<SpriteComponent>(left);
            var rightSprite = CEntMan.GetComponent<SpriteComponent>(right);
            Assert.That(sprites.TryGetLayer((left, leftSprite), comp.DoorLayer, out var leftLayer, false), Is.True);
            Assert.That(sprites.TryGetLayer((right, rightSprite), comp.DoorLayer, out var rightLayer, false), Is.True);
            var leftTransform = leftLayer!.LocalMatrix * leftSprite.LocalMatrix;
            var rightTransform = rightLayer!.LocalMatrix * rightSprite.LocalMatrix;
            var halfOffset = new Vector2(0.25f, 0);
            Assert.That(Vector2.Distance(Vector2.Transform(comp.LeftHinge + halfOffset, leftTransform),
                comp.LeftHinge + owner.Offset), Is.LessThan(0.001f), "Left hinge must stay attached.");
            Assert.That(Vector2.Distance(Vector2.Transform(comp.RightHinge - halfOffset, rightTransform),
                comp.RightHinge + owner.Offset), Is.LessThan(0.001f), "Right hinge must stay attached.");
            Assert.That(Vector2.Transform(halfOffset, leftTransform).X, Is.LessThan(owner.Offset.X - 0.05f));
            Assert.That(Vector2.Transform(-halfOffset, rightTransform).X, Is.GreaterThan(owner.Offset.X + 0.05f));
            var leftTexture = (AtlasTexture) leftSprite[comp.DoorLayer].Texture!;
            var rightTexture = (AtlasTexture) rightSprite[comp.DoorLayer].Texture!;
            Assert.That(leftTexture.SourceTexture, Is.SameAs(rightTexture.SourceTexture));
            Assert.That(leftTexture.SubRegion.Right, Is.EqualTo(rightTexture.SubRegion.Left));
            Assert.That(leftTexture.Width + rightTexture.Width, Is.EqualTo(32), "The split must neither lose nor duplicate columns.");
            var paper = sprites.LayerMapGet(uid, PaperLabelVisuals.Layer);
            var indicator = sprites.LayerMapGet(uid, Content.Client.Lock.Visualizers.LockVisualLayers.Lock);
            Assert.That(leftSprite[paper].Visible, Is.True);
            Assert.That(rightSprite[paper].Visible, Is.False);
            Assert.That(leftSprite[indicator].Visible, Is.False);
            Assert.That(rightSprite[indicator].Visible, Is.True);
            Assert.That(leftSprite.DrawDepth, Is.EqualTo((int) DrawDepth.OverMobs));
            Assert.That(rightSprite.DrawDepth, Is.EqualTo(leftSprite.DrawDepth));
        });

        await RunSeconds(0.4f);
        await Client.WaitAssertion(() =>
        {
            var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value);
            var leftSprite = CEntMan.GetComponent<SpriteComponent>(left);
            var rightSprite = CEntMan.GetComponent<SpriteComponent>(right);
            Assert.That(leftSprite[comp.DoorLayer].Texture, Is.SameAs(comp.BackTexture));
            Assert.That(rightSprite[comp.DoorLayer].Texture, Is.SameAs(comp.RightBackTexture));
            Assert.That(leftSprite.DrawDepth, Is.EqualTo((int) DrawDepth.BelowMobs));
            Assert.That(rightSprite.DrawDepth, Is.EqualTo(leftSprite.DrawDepth));
        });
        await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().CloseStorage(STarget!.Value));
        await RunSeconds(0.05f);
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value);
            Assert.That(comp.Open, Is.False);
            Assert.That(comp.Door, Is.EqualTo(left));
            Assert.That(comp.RightDoor, Is.EqualTo(right));
        });
        await RunSeconds(1.1f);
        await Client.WaitAssertion(() =>
        {
            var uid = CTarget!.Value;
            var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid);
            Assert.That(CEntMan.Deleted(left) && CEntMan.Deleted(right), Is.True);
            Assert.That(CEntMan.GetComponent<SpriteComponent>(uid)[comp.DoorLayer].RsiState.ToString(), Is.EqualTo(comp.ClosedState));
        });

        await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
        await RunSeconds(0.2f);
        await Client.WaitPost(() => right = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value).RightDoor!.Value);
        await Server.WaitPost(() => SEntMan.System<SharedAppearanceSystem>().SetData(STarget!.Value, PaintableVisuals.Prototype, "LockerSteel"));
        await RunSeconds(0.1f);
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value);
            Assert.That(comp.Active, Is.True);
            Assert.That(comp.DoubleDoors, Is.False);
            Assert.That(comp.RightDoor, Is.Null);
            Assert.That(CEntMan.Deleted(right), Is.True);
            Assert.That(comp.FrontTexture, Is.Null, "Single-door repaint must restore ordinary RSI rendering.");
        });
        await Delete(Target!.Value);
    }

    [TestCase("TestAnimatedCloset", "generic_open")]
    [TestCase("TestAnimatedDoubleGunSafe", "shotguncase_open")]
    public async Task RemovingAnimationRestoresTheStaticDoor(string prototype, string openState)
    {
        await SpawnTarget(prototype);
        await Pair.RunUntilSynced();
        await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
        await RunSeconds(0.4f);
        EntityUid door = default;
        EntityUid? rightDoor = null;
        await Client.WaitPost(() =>
        {
            var uid = CTarget!.Value;
            door = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid).Door!.Value;
            rightDoor = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid).RightDoor;
            CEntMan.RemoveComponent<StorageAnimationVisualsComponent>(uid);
        });
        await RunSeconds(0.1f);
        await Client.WaitAssertion(() =>
        {
            var uid = CTarget!.Value;
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            var index = CEntMan.System<SpriteSystem>().LayerMapGet(uid, StorageVisualLayers.Door);
            Assert.That(CEntMan.Deleted(door), Is.True);
            if (rightDoor is { } right)
                Assert.That(CEntMan.Deleted(right), Is.True);
            Assert.That(sprite[index].Visible, Is.True);
            Assert.That(sprite[index].RsiState.ToString(), Is.EqualTo(openState));
        });
    }

    [Test]
    public async Task RepaintingToUnsupportedArtCancelsTheMovingDoor()
    {
        await SpawnTarget("TestAnimatedCrate");
        await Pair.RunUntilSynced();
        await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
        await RunSeconds(0.4f);
        EntityUid door = default;
        await Client.WaitAssertion(() =>
        {
            var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(CTarget!.Value);
            Assert.That(comp.Door, Is.Not.Null);
            door = comp.Door!.Value;
        });
        await Server.WaitPost(() => SEntMan.System<SharedAppearanceSystem>()
            .SetData(STarget!.Value, PaintableVisuals.Prototype, "CrateTrashCartJani"));
        await RunSeconds(0.1f);
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var uid = CTarget!.Value;
            var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid);
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            Assert.That(comp.Active, Is.False);
            Assert.That(comp.AppearanceInitialized, Is.False);
            Assert.That(CEntMan.Deleted(door), Is.True);
            Assert.That(sprite[comp.DoorLayer].Visible, Is.True);
            Assert.That(sprite.BaseRSI!.Path.ToString(), Does.EndWith("Crates/trashcart_jani.rsi"));
        });
    }

    [TestCase("TestAnimatedCloset")]
    [TestCase("TestAnimatedDoubleDetective")]
    public async Task DetachingAndReattachingSnapsToTheCurrentAppearance(string prototype)
    {
        await SpawnTarget(prototype);
        await Pair.RunUntilSynced();
        await Server.WaitPost(() => SEntMan.System<EntityStorageSystem>().OpenStorage(STarget!.Value));
        await RunSeconds(0.4f);
        EntityUid door = default;
        EntityUid? rightDoor = null;
        await Client.WaitAssertion(() =>
        {
            var uid = CTarget!.Value;
            var comp = CEntMan.GetComponent<StorageAnimationVisualsComponent>(uid);
            Assert.That(comp.Door, Is.Not.Null);
            door = comp.Door!.Value;
            rightDoor = comp.RightDoor;
            var transform = CEntMan.GetComponent<TransformComponent>(uid);
            var coordinates = transform.Coordinates;
            var transforms = CEntMan.System<SharedTransformSystem>();
            transforms.DetachEntity(uid);
            transforms.SetCoordinates(uid, coordinates);
            var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
            var appearance = CEntMan.GetComponent<AppearanceComponent>(uid);
            CEntMan.System<AppearanceSystem>().OnChangeData(uid, sprite, appearance);
            Assert.That(comp.Active, Is.False);
            Assert.That(comp.Door, Is.Null);
            Assert.That(comp.RightDoor, Is.Null);
            Assert.That(comp.Phase, Is.EqualTo(1f));
            Assert.That(sprite[comp.DoorLayer].Visible, Is.True);
        });
        await RunSeconds(0.1f);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.Deleted(door), Is.True);
            if (rightDoor is { } right)
                Assert.That(CEntMan.Deleted(right), Is.True);
        });
    }
}
