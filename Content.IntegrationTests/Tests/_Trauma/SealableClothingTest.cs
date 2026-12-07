// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Body;
using Content.Shared.Inventory;
using Content.Trauma.Common.Inventory;
using Content.Arcane.Shared.ModSuits.Components; // Arcane
using Content.Arcane.Shared.ModSuits.Systems; // Arcane

namespace Content.IntegrationTests.Tests._Trauma;

public sealed class SealableClothingTest : InteractionTest
{
    private static readonly EntProtoId Urist = "MobHuman";
    private static readonly EntProtoId Modsuit = "ClothingModsuitStandardPowerCell";
    // Use these to test overslotting and preserving suitstorage clothing when toggling modsuit piece
    private static readonly EntProtoId TankHarness = "ClothingOuterVestTank";
    private static readonly EntProtoId OxygenTank = "OxygenTank";
    private static readonly ProtoId<InventorySlotPrototype> Back = "back";
    private static readonly ProtoId<InventorySlotPrototype> OuterClothing = "outerClothing";
    private static readonly ProtoId<InventorySlotPrototype> SuitStorage = "suitstorage";
    private static readonly ProtoId<InventorySlotPrototype> Head = "head";
    // Removing head when modsuit is sealed should break seals
    private static readonly ProtoId<OrganCategoryPrototype> HeadOrgan = "Head";

    protected override string PlayerPrototype => Urist;

    [SidedDependency(Side.Server)] private InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private ModSuitSystem _modsuits = default!; // Arcane-Edit: Trauma toggle-and-seal systems > modular controls
    [SidedDependency(Side.Server)] private BodySystem _body = default!;

    /// <summary>
    /// Tests modsuit general behavior
    /// </summary>
    [Test]
    public async Task ModsuitTest()
    {
        // Arcane-Edit-Start: check the same equipment lifecycle on the modular suit.
        var coords = SEntMan.GetCoordinates(PlayerCoords);
        var mob = SPlayer;
        var harness = EntityUid.Invalid;
        var tank = EntityUid.Invalid;
        var head = EntityUid.Invalid;
        var helmet = EntityUid.Invalid;

        var modsuit = SEntMan.GetEntity(await SpawnTarget(Modsuit));
        var control = SComp<ModSuitComponent>(modsuit);
        var suit = (modsuit, control);
        var parts = control.PartEntities.ToArray();
        Assert.That(parts, Has.Length.EqualTo(4));

        await Server.WaitPost(() =>
        {
            Assert.That(_inventory.TryEquip(mob, modsuit, Back, silent: true), Is.True);

            harness = SSpawn(TankHarness, coords);
            Assert.That(_inventory.TryEquip(mob, harness, OuterClothing, silent: true), Is.True);

            tank = SSpawn(OxygenTank, coords);
            Assert.That(_inventory.TryEquip(mob, tank, SuitStorage, silent: true), Is.True);

            foreach (var (slot, uid) in parts)
            {
                Assert.That(_modsuits.TryDeployPart(suit, slot, mob), Is.True, slot);
                Assert.That(_inventory.TryGetSlotEntity(mob, slot, out var equipped) && equipped == uid, Is.True, slot);
            }

            var chestplate = control.PartEntities[OuterClothing.Id];
            Assert.That(SComp<ModPartComponent>(chestplate).StoredClothing?.ContainedEntity, Is.EqualTo(harness));
            Assert.That(_inventory.TryGetSlotEntity(mob, SuitStorage, out var suitStorage) && suitStorage == tank, Is.True);
            Assert.That(_modsuits.TryToggleActivation(suit, mob), Is.True);
        });

        await RunSeconds(5.2f);

        await Server.WaitPost(() =>
        {
            Assert.That(control.State, Is.EqualTo(ModSuitState.Active));
            Assert.That(_inventory.TryUnequip(mob, Back, silent: true), Is.False);
            foreach (var (slot, uid) in parts)
            {
                Assert.That(SComp<ModPartComponent>(uid).Sealed, Is.True, slot);
                Assert.That(_inventory.TryUnequip(mob, slot, silent: true), Is.False, slot);
                Assert.That(_modsuits.TryRetractPart(suit, slot, mob), Is.False, slot);
            }

            helmet = control.PartEntities[Head.Id];
            var headOrgan = _body.GetOrgan(mob, HeadOrgan);
            Assert.That(headOrgan, Is.Not.Null);
            head = headOrgan.Value;
            _body.RemoveOrgan(mob, head);
        });

        // A forced unequip returns the part after the inventory has finished clearing its slot.
        await RunSeconds(0.2f);

        await Server.WaitPost(() =>
        {
            Assert.That(control.PartEntities, Has.Count.EqualTo(parts.Length));
            Assert.That(control.State, Is.EqualTo(ModSuitState.Inactive));
            var partsContainer = control.PartsContainer;
            Assert.That(partsContainer!.Contains(helmet), Is.True);
            Assert.That(_modsuits.TryToggleActivation(suit, mob), Is.False, "An incomplete suit must not seal.");

            SDel(head);
            SDel(tank);
            SDel(harness);
            SDel(modsuit);
            foreach (var (_, uid) in parts)
                Assert.That(SDeleted(uid) || SEntMan.IsQueuedForDeletion(uid), Is.True, SToPrettyString(uid));
        });
        // Arcane-Edit-End
    }
}
