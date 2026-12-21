// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Access.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using Content.Shared.Station.Systems;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class BrigmedicEquipmentTest : GameTest
{
    [Test]
    public async Task StationSpawnEquipsWorkingBrigmedicKit()
    {
        var map = await Pair.CreateTestMap();
        var inventory = SEntMan.System<InventorySystem>();
        var spawning = SEntMan.System<StationSpawningSystem>();

        await Server.WaitAssertion(() =>
        {
            var mob = spawning.SpawnPlayerMob(map.GridCoords, "Brigmedic", new HumanoidCharacterProfile(), station: null);

            EntityUid Equipped(string slot, string prototype)
            {
                Assert.That(inventory.TryGetSlotEntity(mob, slot, out var item), Is.True, slot);
                Assert.That(SPrototype(item!.Value)!.ID, Is.EqualTo(prototype), slot);
                return item.Value;
            }

            var headset = Equipped("ears", "ClothingHeadsetBrigmedic");
            var belt = Equipped("belt", "ClothingBeltMedicalEMTBrigmedicFilled");
            Equipped("eyes", "ClothingEyesGlassesMedSec");
            Equipped("pocket1", "WeaponEarthGovLaserPistol");
            Equipped("pocket2", "WeaponDisabler");
            var pda = Equipped("id", "BrigmedicPDA");
            var card = SComp<PdaComponent>(pda).ContainedId;
            Assert.That(card, Is.Not.Null);
            var locker = SEntMan.SpawnAtPosition("LockerBrigmedicFilled", map.GridCoords);

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.System<SharedHandsSystem>().EnumerateHeld(mob).Select(item => SPrototype(item)!.ID),
                    Does.Contain("CaseBrigmedicFilled").And.Contain("SyringeGun"));
                Assert.That(SComp<EncryptionKeyHolderComponent>(headset).Channels.Select(channel => channel.Id),
                    Does.Contain("Medical").And.Contain("Security"));
                Assert.That(SComp<AccessComponent>(card!.Value).Tags.Select(access => access.Id),
                    Does.Contain("Medical").And.Contain("Brig"));
                Assert.That(SComp<StorageComponent>(belt).Container.ContainedEntities.Select(item => SPrototype(item)!.ID),
                    Is.EquivalentTo(new[]
                    {
                        "MedicatedSuture", "RegenerativeMesh", "Bloodpack", "HandheldCrewMonitorBrigmedic",
                        "PillCanisterBicaridine", "PillCanisterDermaline", "PillCanisterDylovene",
                        "PillCanisterIbuprofen", "PillCanisterHyronalin", "PillCanisterTricordrazine",
                    }));
                Assert.That(SComp<EntityStorageComponent>(locker).Contents.ContainedEntities.Select(item => SPrototype(item)!.ID),
                    Does.Contain("ClothingOuterHardsuitBrigmedic").And.Contain("ClothingBackpackDuffelSurgeryFilled")
                        .And.Not.Contain("MaterialBones1"));
            });
        });
    }
}
