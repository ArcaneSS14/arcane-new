using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Managers;
using Content.Server.Administration.UI;
using Content.Server.EUI;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Inventory;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class OutfitEditorTest : InteractionTest
{
    private const string Hat = "ClothingHeadHatBeret";
    private const string Shoes = "ClothingShoesColorBlack";

    [Test]
    public async Task RejectsAnOperatorWithoutTheSetOutfitPermission()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var editor = OpenEditor(net, promote: false);
            editor.HandleMessage(new OutfitEditorMessage.Custom([new("head", Hat, false)]));

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(SEntMan.GetEntity(net), "head", out _), Is.False);
        });
        await RunTicks(15);
    }

    private SetOutfitEui OpenEditor(NetEntity target, bool promote)
    {
        var player = Server.PlayerMan.GetSessionById(ClientSession.UserId);
        var admins = Server.ResolveDependency<IAdminManager>();
        if (promote)
            admins.PromoteHost(player);
        else
            admins.DeAdmin(player);

        var editor = new SetOutfitEui(target);
        Server.ResolveDependency<EuiManager>().OpenEui(editor, player);
        return editor;
    }
}
