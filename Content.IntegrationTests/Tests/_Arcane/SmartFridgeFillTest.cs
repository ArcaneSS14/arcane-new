using Content.IntegrationTests.Fixtures;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class SmartFridgeFillTest : GameTest
{
    [Test]
    public async Task AppearanceTracksContainerFillLevels()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var fridge = SSpawnAtPosition("SmartFridge", map.GridCoords);
            var containers = Server.System<SharedContainerSystem>();
            var appearance = Server.System<SharedAppearanceSystem>();
            var inventory = containers.GetContainer(fridge, "smart_fridge_inventory");

            void AssertLevel(int expected)
            {
                Assert.That(appearance.TryGetData<int>(fridge, StorageFillVisuals.FillLevel, out var level), Is.True);
                Assert.That(level, Is.EqualTo(expected));
            }

            AssertLevel(0);
            for (var i = 1; i <= 31; i++)
            {
                var item = SSpawnAtPosition("PillCanister", map.GridCoords);
                Assert.That(containers.Insert(item, inventory), Is.True);
                if (i is 1 or 10)
                    AssertLevel(1);
                else if (i is 11 or 20)
                    AssertLevel(2);
                else if (i is 21 or 30 or 31)
                    AssertLevel(3);
            }

            for (var i = 30; i >= 0; i--)
            {
                Assert.That(containers.TryRemoveFromContainer(inventory.ContainedEntities[^1]), Is.True);
                if (i is 10 or 1)
                    AssertLevel(1);
                else if (i is 30 or 21)
                    AssertLevel(3);
                else if (i is 20 or 11)
                    AssertLevel(2);
                else if (i == 0)
                    AssertLevel(0);
            }
        });
    }
}
