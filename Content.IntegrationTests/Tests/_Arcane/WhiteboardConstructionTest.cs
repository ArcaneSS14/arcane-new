using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Stacks;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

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
}
