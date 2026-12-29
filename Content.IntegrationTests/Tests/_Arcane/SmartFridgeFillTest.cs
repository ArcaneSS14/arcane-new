using Content.IntegrationTests.Fixtures;
using Content.Shared.SmartFridge;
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
            var settings = SComp<SmartFridgeComponent>(fridge);
            var itemsPerLevel = Math.Max(1, settings.FillItemsPerLevel);
            var maxLevel = SComp<StorageFillVisualizerComponent>(fridge).MaxFillLevels;
            var inventory = containers.GetContainer(fridge, settings.Container);

            void AssertLevel(int expected)
            {
                Assert.That(appearance.TryGetData<int>(fridge, StorageFillVisuals.FillLevel, out var level), Is.True);
                Assert.That(level, Is.EqualTo(expected));
            }

            void InsertItem(int expected)
            {
                var item = SSpawnAtPosition("PillCanister", map.GridCoords);
                Assert.That(containers.Insert(item, inventory), Is.True);
                AssertLevel(expected);
            }

            void RemoveItem(int expected)
            {
                Assert.That(containers.TryRemoveFromContainer(inventory.ContainedEntities[^1]), Is.True);
                AssertLevel(expected);
            }

            AssertLevel(0);
            for (var level = 1; level <= maxLevel; level++)
            {
                for (var item = 0; item < itemsPerLevel; item++)
                    InsertItem(level);
            }

            // One extra item must not increase the level beyond the visualizer's limit.
            InsertItem(maxLevel);
            RemoveItem(maxLevel);

            for (var level = maxLevel; level > 0; level--)
            {
                for (var item = 1; item < itemsPerLevel; item++)
                    RemoveItem(level);

                RemoveItem(level - 1);
            }
        });
    }
}
