using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Stacks;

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

        var rods = ToServer(await PlaceInHands(Rod, 5));
        var plastic = await SpawnEntity(("Plastic", 6), SEntMan.GetCoordinates(PlayerCoords));
        await Interact();
        AssertPrototype("ArcanePortableWhiteboard");

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<StackComponent>(rods).Count, Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<StackComponent>(plastic).Count, Is.EqualTo(1));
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
