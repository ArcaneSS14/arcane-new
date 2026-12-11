using Content.Server.Access.Systems;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Access;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class OutfitEditorTest
{
    [Test]
    public async Task StaleCardDraftCannotRestoreRemovedAccess()
    {
        const string pda = "PassengerPDA";
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            EquipForOutfitTest(target, "jumpsuit", GrayUniform);
            var equipped = EquipForOutfitTest(target, "id", pda);
            Assert.That(SEntMan.System<IdCardSystem>().TryGetIdCard(equipped, out var card), Is.True);
            var access = SEntMan.System<AccessSystem>();
            Assert.That(access.TrySetTags(card.Owner, ["Bar"]), Is.True);

            var editor = OpenEditor(net, promote: true);
            var original = editor.InspectPdaCard(target, pda, worn: true);
            Assert.That(original, Is.Not.Null);
            Assert.That(access.TrySetTags(card.Owner, ["Chemistry"]), Is.True);
            editor.HandleMessage(new OutfitEditorMessage.Custom([], original! with { FullName = "Test Name", UseCharacterName = false }));

            Assert.That(editor.IsShutDown, Is.False);
            Assert.That(access.TryGetTags(card.Owner), Is.EquivalentTo(new[] { new ProtoId<AccessLevelPrototype>("Chemistry") }));
            editor.Close();
        });
        await RunTicks(15);
    }
}
