using System.Linq;
using Content.Arcane.Client.NoticeBoard;
using Content.Arcane.Client.Paper;
using Content.Arcane.Shared.NoticeBoard;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Paper;
using Content.Shared.Storage;
using static Content.Shared.Paper.PaperComponent;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class NoticeBoardTest : InteractionTest
{
    private const StorageComponent.StorageUiKey BoardKey = StorageComponent.StorageUiKey.Key;

    [Test]
    public async Task NoticeCanBeReadAndTakenOnARealWall()
    {
        await Spawn("WallSolid");
        var board = await SpawnTarget("NoticeBoard");
        var notice = await PlaceInHands("PaperOffice");
        await Interact();
        await Activate();
        await Pair.RunUntilSynced();

        Assert.That(TryGetBui(BoardKey, out _, board), Is.True);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<StorageComponent>(SEntMan.GetEntity(board))
            .Container.Contains(SEntMan.GetEntity(notice)), Is.True));
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice), Is.True);
        await CloseBui(BoardKey, board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False);

        await Activate();
        await Pair.RunUntilSynced();
        await SendBui(BoardKey, new NoticeBoardTakeMessage(notice), board);
        await Server.WaitAssertion(() =>
        {
            var original = SEntMan.GetEntity(notice);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(original));
            Assert.That(SEntMan.GetComponent<StorageComponent>(SEntMan.GetEntity(board)).Container.Contains(original), Is.False);
        });
    }

    [Test]
    public async Task PinnedOriginalOpensInNativePaperWindowAndCanBeTaken()
    {
        const string text = "[bold]Shift notice[/bold]\nSigned by Urist.";
        var board = await SpawnTarget("NoticeBoard");
        await Activate();
        await Pair.RunUntilSynced();
        await AssertBoardEntries();

        var notice = await PlaceInHands("PaperOffice");
        var outside = await Spawn("PaperOffice");
        var stamp = new StampDisplayInfo { StampedName = "Shift supervisor", StampedColor = Color.Red };
        await Server.WaitPost(() =>
        {
            var uid = SEntMan.GetEntity(notice);
            var paper = SEntMan.GetComponent<PaperComponent>(uid);
            var system = SEntMan.System<PaperSystem>();
            system.SetContent(uid, text);
            system.TryStamp((uid, paper), stamp, "paper_stamp-generic");
        });
        await Interact();
        await Pair.RunUntilSynced();

        Assert.That(TryGetBui(BoardKey, out var boardBui, board), Is.True);
        Assert.That(boardBui, Is.TypeOf<NoticeBoardBoundUserInterface>());
        await AssertBoardEntries(notice);
        await Client.WaitAssertion(() =>
        {
            var ui = CEntMan.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetUiState<NoticeBoardState>(CEntMan.GetEntity(board), BoardKey, out var state), Is.True);
            Assert.That(state!.Entries.Single().PrototypeId, Is.EqualTo("PaperOffice"));
            Assert.That(state.Entries.Single().LiteralName, Is.Null);
        });

        const string customName = "Shift schedule";
        await Server.WaitPost(() => SEntMan.System<MetaDataSystem>().SetEntityName(SEntMan.GetEntity(notice), customName));
        await RunTicks(15);
        await Client.WaitAssertion(() =>
        {
            var ui = CEntMan.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetUiState<NoticeBoardState>(CEntMan.GetEntity(board), BoardKey, out var state), Is.True);
            Assert.That(state!.Entries.Single().LiteralName, Is.EqualTo(customName));
        });

        await SendBui(BoardKey, new NoticeBoardReadMessage(outside), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, outside, shouldSucceed: false), Is.False);
        await SendBui(BoardKey, new NoticeBoardTakeMessage(outside), board);
        await Server.WaitAssertion(() => Assert.That(HandSys.GetActiveItem(SPlayer), Is.Null));

        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out var paperBui, notice), Is.True);
        Assert.That(paperBui, Is.TypeOf<ArcanePaperBoundUserInterface>());
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.GetEntity(notice);
            Assert.That(SEntMan.GetComponent<StorageComponent>(SEntMan.GetEntity(board)).Container.Contains(uid), Is.True);
            Assert.That(SUiSys.TryGetUiState<PaperBoundUserInterfaceState>(uid, PaperUiKey.Key, out var paper), Is.True);
            Assert.That(paper!.Mode, Is.EqualTo(PaperAction.Read));
            Assert.That(paper.Text, Is.EqualTo(text));
            Assert.That(paper.StampedBy, Is.EqualTo(new[] { stamp }));
        });

        // A freestanding board must close the original even though the paper would still pass a range check.
        await CloseBui(BoardKey, board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False);
        await Activate();
        await Pair.RunUntilSynced();
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice), Is.True);

        // A failed attempt with both hands occupied must leave the original on the board.
        await PlaceInHands("PaperOffice");
        await Server.WaitPost(() =>
        {
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, SEntMan.GetEntity(outside)), Is.True);
            Assert.That(HandSys.TryGetEmptyHand(SPlayer, out _), Is.False);
        });
        await SendBui(BoardKey, new NoticeBoardTakeMessage(notice), board);
        await AssertBoardEntries(notice);
        await DeleteHeldEntity();

        await SendBui(BoardKey, new NoticeBoardTakeMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False);
        await SendBui(BoardKey, new NoticeBoardReadMessage(notice), board);
        Assert.That(TryGetBui(PaperUiKey.Key, out _, notice, shouldSucceed: false), Is.False, "A removed notice is not reachable through its old board.");
        await Server.WaitAssertion(() =>
        {
            var original = SEntMan.GetEntity(notice);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(original));
            Assert.That(SEntMan.GetComponent<StorageComponent>(SEntMan.GetEntity(board)).Container.Contains(original), Is.False);
            Assert.That(SEntMan.GetComponent<PaperComponent>(original).Content, Is.EqualTo(text));
        });
        await AssertBoardEntries();
        await CloseBui(BoardKey, board);

        async Task AssertBoardEntries(params NetEntity[] expected)
        {
            await Client.WaitAssertion(() =>
            {
                var ui = CEntMan.System<SharedUserInterfaceSystem>();
                Assert.That(ui.TryGetUiState<NoticeBoardState>(CEntMan.GetEntity(board), BoardKey, out var state), Is.True);
                Assert.That(state!.Entries.Select(entry => entry.Item), Is.EqualTo(expected));
            });
        }
    }
}
