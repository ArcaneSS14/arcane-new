using Content.Shared.Inventory;

namespace Content.IntegrationTests.Tests;

public sealed partial class InventoryHelpersTest
{
    [TestPrototypes]
    private const string BlockerPrototype = """
- type: entity
  id: TestLocalizedSlotBlocker
  parent: ClothingOuterCoatTrench
  components:
  - type: SlotBlock
    slots: HEAD
""";

    [Test]
    public async Task TechleadBlockedSlotsReturnLocalizedItemAwareDenials()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var wearer = SSpawnAtPosition("MobHuman", map.GridCoords);
            var blocker = SSpawnAtPosition("TestLocalizedSlotBlocker", map.GridCoords);
            var inv = Server.System<InventorySystem>();
            Assert.That(inv.TryEquip(wearer, blocker, "outerClothing", force: true), Is.True);
            var hat = SSpawnAtPosition("ClothingHeadHelmetKendoMen", map.GridCoords);
            var expected = Loc.GetString("slot-block-component-blocked", ("item", blocker));
            Assert.That(inv.CanEquip(wearer, hat, "head", out var equipReason), Is.False);
            Assert.That(equipReason, Is.EqualTo(expected));
            Assert.That(inv.TryEquip(wearer, hat, "head"), Is.False);
            Assert.That(inv.TryEquip(wearer, hat, "head", force: true), Is.True);
            Assert.That(inv.CanUnequip(wearer, "head", out var unequipReason), Is.False);
            Assert.That(unequipReason, Is.EqualTo(expected));
            Assert.That(inv.TryUnequip(wearer, "head"), Is.False);
            var wrongSlot = SSpawnAtPosition("ClothingOuterCoatTrench", map.GridCoords);
            Assert.That(inv.CanEquip(wearer, wrongSlot, "shoes", out var keyReason), Is.False);
            Assert.That(keyReason, Is.EqualTo(Loc.GetString("inventory-component-can-equip-does-not-fit")));
        });
    }
}
