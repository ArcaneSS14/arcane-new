using Content.Client.Materials.UI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Power.Components;
using Content.Shared.Lathe;
using Content.Shared.Materials;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class MaterialEjectionUiTest : InteractionTest
{
    [Test]
    public async Task EjectionRequiresAnOpenMaterialInterface()
    {
        await SpawnTarget("Autolathe");
        var storage = Server.System<SharedMaterialStorageSystem>();
        var sheetVolume = 0;
        await Server.WaitAssertion(() =>
        {
            sheetVolume = storage.GetSheetVolume(ProtoMan.Index<MaterialPrototype>("Steel"));
            Assert.That(sheetVolume, Is.Positive);
            Assert.That(storage.TryChangeMaterialAmount(STarget!.Value, "Steel", 2 * sheetVolume), Is.True);
            SEntMan.RemoveComponent<ApcPowerReceiverComponent>(STarget.Value);
            SUiSys.OpenUi(STarget.Value, LatheUiKey.Key, SPlayer);
            Assert.That(SUiSys.IsUiOpen(STarget.Value, LatheUiKey.Key, SPlayer), Is.True);
        });

        await Pair.RunUntilSynced();
        Assert.That(TryGetBui(LatheUiKey.Key, out _), Is.True);

        await ClickEject();
        await AssertAmount(sheetVolume);

        await CloseBui(LatheUiKey.Key);

        // A stale button callback after closing the interface must not eject more material.
        await ClickEject();
        await AssertAmount(sheetVolume);

        async Task ClickEject()
        {
            await Client.WaitPost(() => UiMan.GetUIController<MaterialStorageUIController>()
                .SendLatheEjectMessage(CTarget!.Value, LatheUiKey.Key, "Steel", 1));
            await RunTicks(15);
        }

        Task AssertAmount(int amount) => Server.WaitAssertion(() =>
            Assert.That(storage.GetMaterialAmount(STarget!.Value, "Steel"), Is.EqualTo(amount)));
    }
}
