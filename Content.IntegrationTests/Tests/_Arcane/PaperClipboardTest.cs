#nullable enable
using System.Linq;
using Content.Arcane.Client.Clipboard;
using Content.Arcane.Client.Paper;
using Content.Arcane.Shared.Clipboard;
using Content.Arcane.Shared.Paper;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Paper;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class PaperClipboardTest : InteractionTest
{
    [Test]
    public async Task HeldClipboardOpensTheContainedPaperAndClosesItWithTheList()
    {
        await SpawnTarget("BoxFolderClipboardEmpty");
        var sheet = await InsertPaper();
        await Server.WaitAssertion(() => Assert.That(HandSys.TryPickup(SPlayer, STarget!.Value), Is.True));
        await Activate();
        await Pair.RunUntilSynced();

        await SendBui(PaperClipboardUiKey.Key, new PaperClipboardMessage(PaperClipboardAction.Read, sheet));
        Assert.That(TryGetBui(PaperComponent.PaperUiKey.Key, out var paperWindow, sheet), Is.True);
        Assert.That(paperWindow, Is.TypeOf<ArcanePaperBoundUserInterface>());

        await CloseBui(PaperClipboardUiKey.Key);
        Assert.That(TryGetBui(PaperComponent.PaperUiKey.Key, out _, sheet, shouldSucceed: false), Is.False);
    }

    [Test]
    public async Task ListSignUsesTheNormalSignatureStampAndCurrentPen()
    {
        await SpawnTarget("BoxFolderClipboardEmpty");
        var sheet = await InsertPaper();
        var serverSheet = SEntMan.GetEntity(sheet);
        await Server.WaitPost(() => SEntMan.System<MetaDataSystem>().SetEntityName(SPlayer, "Urist Signer"));
        await Activate();
        await Pair.RunUntilSynced();

        await Sign();
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<PaperComponent>(serverSheet).StampedBy, Is.Empty));

        await InteractUsing("Pen");
        await Sign();
        await Server.WaitAssertion(() =>
        {
            var paper = SEntMan.GetComponent<PaperComponent>(serverSheet);
            Assert.That(paper.StampState, Is.EqualTo("paper_stamp-signature"));
            Assert.That(paper.StampedBy.Single().StampedName, Is.EqualTo("Urist Signer"));
        });

        await Server.WaitPost(() => SEntMan.System<MetaDataSystem>().SetEntityName(SPlayer, "Urist Witness"));
        await Sign();
        await Server.WaitAssertion(() => Assert.That(
            SEntMan.GetComponent<PaperComponent>(serverSheet).StampedBy.Select(stamp => stamp.StampedName),
            Is.EqualTo(new[] { "Urist Signer", "Urist Witness" })));
        await CloseBui(PaperClipboardUiKey.Key);

        Task Sign() => SendBui(PaperClipboardUiKey.Key, new PaperClipboardMessage(PaperClipboardAction.Sign, sheet));
    }

    [Test]
    public async Task ListReplicatesPrototypeNamesAndLiteralOverridesSeparately()
    {
        await SpawnTarget("BoxFolderClipboardEmpty");
        var sheet = await InsertPaper();
        await InteractUsing("Pen");
        await Activate();
        await Pair.RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            Assert.That(CUiSys.TryGetUiState<PaperClipboardState>(CTarget!.Value, PaperClipboardUiKey.Key, out var state), Is.True);
            Assert.That(state!.Pen, Is.EqualTo(new PaperClipboardName("Pen", null)));
            Assert.That(state.Papers.Single().Name, Is.EqualTo(new PaperClipboardName("Paper", null)));
        });

        const string literal = "[bold]Shift note[/bold]";
        await SendBui(PaperClipboardUiKey.Key, new PaperClipboardMessage(PaperClipboardAction.Rename, sheet, literal));
        await Pair.RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            Assert.That(CUiSys.TryGetUiState<PaperClipboardState>(CTarget!.Value, PaperClipboardUiKey.Key, out var state), Is.True);
            Assert.That(state!.Papers.Single().Name, Is.EqualTo(new PaperClipboardName(null, literal)));
        });
        await CloseBui(PaperClipboardUiKey.Key);
    }

    [Test]
    public async Task EditSignAndEjectUseTheOriginalPaperAndRequireTheAttachedPen()
    {
        const string original = "[bold]Shift record[/bold]\n[signature]";
        const string edited = "[bold]Cargo shift record[/bold]\n[signature]";
        const string signed = "[bold]Cargo shift record[/bold]\nUrist Reader";
        const string renamed = "Cargo shift record";

        await SpawnTarget("BoxFolderClipboardEmpty");
        var sheet = await InsertPaper();
        var serverSheet = SEntMan.GetEntity(sheet);
        await Server.WaitPost(() =>
        {
            SEntMan.System<PaperSystem>().SetContent(serverSheet, original);
            SEntMan.System<MetaDataSystem>().SetEntityName(SPlayer, "Urist Reader");
        });
        await Activate();
        await Pair.RunUntilSynced();
        Assert.That(TryGetBui(PaperClipboardUiKey.Key, out var board), Is.True);
        Assert.That(board, Is.TypeOf<PaperClipboardBoundUserInterface>());

        // Readers need no pen. A pen held in hand does not unlock editing of a clipped sheet.
        await Command(PaperClipboardAction.Read);
        Assert.That(TryGetBui(PaperComponent.PaperUiKey.Key, out var paperWindow, sheet), Is.True);
        Assert.That(paperWindow, Is.TypeOf<ArcanePaperBoundUserInterface>());
        await PlaceInHands("Pen");
        await Command(PaperClipboardAction.Rename, "Must not change");
        await SendBui(PaperComponent.PaperUiKey.Key, new PaperFieldMessage(PaperFieldKind.Signature, 0, "", original), sheet);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<PaperComponent>(serverSheet).Content, Is.EqualTo(original));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(serverSheet).EntityName, Is.Not.EqualTo("Must not change"));
        });

        await Interact(); // Use the held pen on the clipboard, not the paper.
        await Command(PaperClipboardAction.Write);
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.Null);
            Assert.That(SEntMan.GetComponent<PaperComponent>(serverSheet).Mode, Is.EqualTo(PaperComponent.PaperAction.Write));
        });

        await SendBui(PaperComponent.PaperUiKey.Key, new PaperComponent.PaperInputTextMessage(edited), sheet);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<PaperComponent>(serverSheet).Content, Is.EqualTo(edited)));
        await SendBui(PaperComponent.PaperUiKey.Key, new PaperFieldMessage(PaperFieldKind.Signature, 0, "", edited), sheet);

        await Command(PaperClipboardAction.Rename, "Bad\u0007title");
        await Command(PaperClipboardAction.Rename, new string(' ', PaperClipboardComponent.TitleLimit) + "a");
        await Command(PaperClipboardAction.Rename, "   ");
        await Server.WaitAssertion(() => Assert.That(
            SEntMan.GetComponent<MetaDataComponent>(serverSheet).EntityName,
            Is.EqualTo(SEntMan.GetComponent<MetaDataComponent>(serverSheet).EntityPrototype!.Name)));
        await Command(PaperClipboardAction.Rename, " " + renamed + " ");

        await Server.WaitAssertion(() =>
        {
            var paper = SEntMan.GetComponent<PaperComponent>(serverSheet);
            Assert.That(paper.Content, Is.EqualTo(signed));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(serverSheet).EntityName, Is.EqualTo(renamed));
            var stamp = new StampDisplayInfo { StampedName = "Captain", StampLargeIcon = "large_stamp-cap.png" };
            Assert.That(SEntMan.System<PaperSystem>().TryStamp((serverSheet, paper), stamp, "paper_stamp-cap"), Is.True);
        });

        // Stamping the original does not prevent reading or retrieval, but an ordinary pen cannot modify it.
        await Command(PaperClipboardAction.Rename, "Must still not change");
        await Command(PaperClipboardAction.Eject);
        await Server.WaitAssertion(() =>
        {
            var paper = SEntMan.GetComponent<PaperComponent>(serverSheet);
            Assert.That(paper.Content, Is.EqualTo(signed));
            Assert.That(paper.StampedBy.Single().StampLargeIcon, Is.EqualTo("large_stamp-cap.png"));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(serverSheet).EntityName, Is.EqualTo(renamed));
            Assert.That(SEntMan.System<SharedContainerSystem>().TryGetContainingContainer(serverSheet, out var container) &&
                container.Owner == STarget, Is.False);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(serverSheet));
        });
        await CloseBui(PaperClipboardUiKey.Key);

        Task Command(PaperClipboardAction action, string title = "")
            => SendBui(PaperClipboardUiKey.Key, new PaperClipboardMessage(action, sheet, title));
    }
    private async Task<NetEntity> InsertPaper()
    {
        // The helper that takes an item specification resolves "Paper" as a stack of crafting material.
        var sheet = await Spawn("Paper", PlayerCoords);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<PaperComponent>(SEntMan.GetEntity(sheet)), Is.True));
        await Pickup(sheet);
        await Interact();
        await Server.WaitAssertion(() =>
        {
            var storage = SEntMan.GetComponent<StorageComponent>(STarget!.Value);
            Assert.That(storage.Container.Contains(SEntMan.GetEntity(sheet)), Is.True);
        });
        return sheet;
    }

}
