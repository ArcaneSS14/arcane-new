using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Stacks;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class WhiteboardConstructionTest : InteractionTest
{
    [Test]
    public async Task ConstructsBoardFromFourRodsAndFivePlasticSheets()
    {
        var secondTile = SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(TargetCoords).Offset(Vector2.UnitX));
        await SetTile(Plating, secondTile, MapData.Grid);
        await Pair.RunUntilSynced();
        await StartConstruction("ArcanePortableWhiteboard");

        await Client.WaitAssertion(() =>
        {
            var ghost = CTarget!.Value;
            var sprite = CEntMan.System<SpriteSystem>();
            Assert.That(sprite.TryGetLayer(ghost, "paint", out var paint, false), Is.True);
            Assert.That(paint!.Texture, Is.Not.InstanceOf<OwnedTexture>());
        });

        var rods = ToServer(await PlaceInHands(Rod, 5));
        var plastic = await SpawnEntity(("Plastic", 6), SEntMan.GetCoordinates(PlayerCoords));
        await Interact();
        AssertPrototype("ArcanePortableWhiteboard");
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.System<SpriteSystem>();
            Assert.That(sprite.TryGetLayer(CTarget!.Value, "paint", out var paint, false), Is.True);
            Assert.That(paint!.Texture, Is.InstanceOf<OwnedTexture>());
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<StackComponent>(rods).Count, Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<StackComponent>(plastic).Count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task CraftsMarkerFromOnePlasticRodAndCloth()
    {
        var coordinates = SEntMan.GetCoordinates(PlayerCoords);
        var plastic = await SpawnEntity((Plastic, 2), coordinates);
        var rods = await SpawnEntity((Rod, 2), coordinates);
        var cloth = await SpawnEntity(("MaterialCloth", 2), coordinates);

        await CraftItem("ArcaneWhiteboardMarker");
        await FindEntity("ArcaneWhiteboardMarker");

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<StackComponent>(plastic).Count, Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<StackComponent>(rods).Count, Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<StackComponent>(cloth).Count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ConstructionRequiresBothFloorTiles()
    {
        var secondTile = SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(TargetCoords).Offset(Vector2.UnitX));
        await SetTile(null, secondTile, MapData.Grid);
        await Pair.RunUntilSynced();
        await StartConstruction("ArcanePortableWhiteboard", shouldSucceed: false);
    }

    [TestCase(0, 1, 0)]
    [TestCase(90, 0, 1)]
    [TestCase(180, -1, 0)]
    [TestCase(270, 0, -1)]
    public async Task PlacementRejectsAnOverlappingStandWithOriginOutsideTheFootprint(int degrees, int x, int y)
    {
        const string board = "ArcanePortableWhiteboard";
        var offset = new Vector2(x, y);
        var second = SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(TargetCoords).Offset(offset));
        var beyond = SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(TargetCoords).Offset(2 * offset));
        await SetTile(Plating, second, MapData.Grid);
        await SetTile(Plating, beyond, MapData.Grid);
        var obstruction = ToServer(await Spawn(board, beyond));
        var angle = Angle.FromDegrees(degrees);
        await Server.WaitAssertion(() =>
        {
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetLocalRotation(obstruction, angle + Angle.FromDegrees(180));
            Assert.That(transform.AnchorEntity(obstruction), Is.True);
        });
        await Pair.RunUntilSynced();

        var recipe = ProtoMan.Index<Content.Shared.Construction.Prototypes.ConstructionPrototype>(board);
        await Client.WaitAssertion(() =>
            Assert.That(CConSys.TrySpawnGhost(recipe, CEntMan.GetCoordinates(TargetCoords),
                angle.GetCardinalDir(), out _), Is.False));

        await SpawnEntity((Rod, 4), SEntMan.GetCoordinates(PlayerCoords));
        await SpawnEntity((Plastic, 5), SEntMan.GetCoordinates(PlayerCoords));
        Task<bool> rejected = default!;
        await Server.WaitPost(() =>
        {
            rejected = SConstruction.TryStartStructureConstruction(SPlayer, board, SEntMan.GetCoordinates(TargetCoords), angle);
        });
        Assert.That(rejected.IsCompletedSuccessfully, Is.True, "Occupied space must not start a build delay.");
        Assert.That(await rejected, Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PlacementIsRecheckedBeforeConsumingMaterials(bool placeObstacle)
    {
        const string board = "ArcanePortableWhiteboard";
        var origin = SEntMan.GetCoordinates(TargetCoords);
        var second = SEntMan.GetNetCoordinates(origin.Offset(Vector2.UnitX));
        await SetTile(Plating, second, MapData.Grid);
        await SpawnEntity((Rod, 4), SEntMan.GetCoordinates(PlayerCoords));
        await SpawnEntity((Plastic, 5), SEntMan.GetCoordinates(PlayerCoords));
        await Pair.RunUntilSynced();

        Task<bool> started = default!;
        await Server.WaitPost(() =>
            started = SConstruction.TryStartStructureConstruction(SPlayer, board, origin, Angle.Zero));
        Assert.That(started.IsCompleted, Is.False);
        Assert.That(ActiveDoAfters, Is.Not.Empty);

        if (placeObstacle)
            await Spawn("WallSolid", second);
        else
            await SetTile(null, second, MapData.Grid);
        await AwaitDoAfters();
        Assert.That(await started, Is.False);

        await Server.WaitAssertion(() =>
        {
            var stacks = SEntMan.EntityQuery<StackComponent>(includePaused: true).ToArray();
            Assert.That(stacks.Where(x => x.StackTypeId.Id == "MetalRod").Sum(x => x.Count), Is.EqualTo(4));
            Assert.That(stacks.Where(x => x.StackTypeId.Id == "Plastic").Sum(x => x.Count), Is.EqualTo(5));
        });
    }

    [TestCase(0, 1, 0)]
    [TestCase(90, 0, 1)]
    public async Task WrenchRequiresBothFloorTilesToBeClear(int degrees, int x, int y)
    {
        var secondTile = SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(TargetCoords).Offset(new Vector2(x, y)));
        await SetTile(null, secondTile, MapData.Grid);
        await SpawnTarget("ArcanePortableWhiteboard");
        var board = STarget!.Value;
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetLocalRotation(board, Angle.FromDegrees(degrees)));
        await PlaceInHands("Wrench");
        await Interact();
        await AssertAnchored(false);

        await SetTile(Plating, secondTile, MapData.Grid);
        var wall = ToServer(await Spawn("WallSolid", secondTile));
        await Interact();
        await AssertAnchored(false);

        await Delete(wall);
        await Server.WaitPost(() =>
        {
            // The wall can displace an unanchored board. Put it back before testing clear floor.
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetCoordinates(board, transform.WithEntityId(SEntMan.GetCoordinates(TargetCoords), MapData.Grid.Owner));
            transform.SetLocalRotation(board, Angle.FromDegrees(degrees));
            SEntMan.System<SharedPhysicsSystem>().SetLinearVelocity(board, Vector2.Zero);
        });
        await Pair.RunUntilSynced();
        await Interact(awaitDoAfters: false);
        Assert.That(ActiveDoAfters, Is.Not.Empty, "Two clear floor tiles should let the wrench start anchoring.");
        await SetTile(null, secondTile, MapData.Grid);
        await AwaitDoAfters();
        await AssertAnchored(false);

        await SetTile(Plating, secondTile, MapData.Grid);
        await Pair.RunUntilSynced();
        await Interact();
        await AssertAnchored(true);

        Task AssertAnchored(bool anchored) => Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<TransformComponent>(board).Anchored, Is.EqualTo(anchored)));
    }

    [Test]
    public async Task UnanchoredBoardCanBeDisassembled()
    {
        await StartDeconstruction("ArcanePortableWhiteboard");
        var board = STarget!.Value;
        await PlaceInHands(Screw);
        await Interact();
        await RunTicks(5);

        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(board), Is.False));
    }

    [Test]
    public async Task BoardCanBeDestroyedByStructuralDamage()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        var board = STarget!.Value;
        await Server.WaitPost(() =>
            SEntMan.System<DamageableSystem>().TryChangeDamage(board,
                new DamageSpecifier { DamageDict = { ["Structural"] = 100 } }, ignoreResistances: true));
        await RunTicks(5);

        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(board), Is.False));
    }
}
