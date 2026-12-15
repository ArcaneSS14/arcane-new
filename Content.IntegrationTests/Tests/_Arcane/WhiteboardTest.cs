#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Arcane.Client.Paint;
using Content.Arcane.Client.Whiteboard;
using Content.Arcane.Shared.Paint;
using Content.Arcane.Shared.Whiteboard;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class WhiteboardTest : InteractionTest
{
    private WhiteboardStrokeSendSystem? _controlledSender;

    [TearDown]
    public async Task ResetStrokeSendClock()
    {
        if (_controlledSender is { } sender)
            await Client.WaitPost(sender.ResetSendTimeOverride);
    }

    [Test]
    public async Task OnlyActiveMarkerDrawsAndReplicates()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await Server.WaitPost(() => SUiSys.OpenUi(STarget!.Value, WhiteboardUiKey.Key, SPlayer));
        await Pair.RunUntilSynced();

        foreach (var item in new[] { "Pen", "CrayonRed" })
        {
            await PlaceInHands(item);
            await SendBui(WhiteboardUiKey.Key, Stroke((1, 1)));
            await AssertBlank();
        }

        await DeleteHeldEntity();
        await SendBui(WhiteboardUiKey.Key, Stroke((1, 1)));
        await AssertBlank();

        await PlaceInHands("ArcaneWhiteboardMarker");
        await SendBui(WhiteboardUiKey.Key, Stroke((-PaintBrush.PointMargin - 1, 2), (7, 2)));
        await AssertBlank();
        await SendBui(WhiteboardUiKey.Key, Stroke((1, 1), (8, 1)));

        await Server.WaitAssertion(() =>
        {
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(STarget!.Value).Image!;
            Assert.That(image.Pixels.Count(pixel => pixel != 0), Is.EqualTo(8));
            var board = SEntMan.GetComponent<WhiteboardComponent>(STarget.Value);
            Assert.That(board.LastPainter, Is.EqualTo(SPlayer));
            Assert.That(board.SavedPixels, Is.EqualTo(image.Pixels));
        });
        await Client.WaitAssertion(() =>
        {
            var image = CEntMan.GetComponent<PaintSurfaceComponent>(ToClient(STarget!.Value)).Image!;
            Assert.That(image.GetPixel(image.Width + 6), Is.EqualTo(Color.Red));
        });
        await CloseBui(WhiteboardUiKey.Key);
    }

    [Test]
    public async Task PixelEraserOnlyChangesSelectedPixelsAndRequiresMarker()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await PlaceInHands("ArcaneWhiteboardMarker");
        await Interact();
        await Pair.RunUntilSynced();
        await SendBui(WhiteboardUiKey.Key, Stroke((108, 29), (111, 29)));

        var erase = new WhiteboardStrokeMessage(Color.Red, [(109, 29), (110, 29)], true);
        await PlaceInHands("Pen");
        await SendBui(WhiteboardUiKey.Key, erase);
        await Server.WaitAssertion(() =>
        {
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(STarget!.Value).Image!;
            Assert.That(image.GetPixel(29 * image.Width + 109), Is.EqualTo(Color.Red));
        });

        await PlaceInHands("ArcaneWhiteboardMarker");
        await SendBui(WhiteboardUiKey.Key, erase);
        await Server.WaitAssertion(() =>
        {
            var target = STarget!.Value;
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(target).Image!;
            Assert.That(image.Size, Is.EqualTo(new Vector2i(112, 30)));
            Assert.That(image.Pixels[29 * image.Width + 109], Is.Zero);
            Assert.That(image.Pixels[29 * image.Width + 110], Is.Zero);
            Assert.That(image.GetPixel(29 * image.Width + 108), Is.EqualTo(Color.Red));
            Assert.That(image.GetPixel(29 * image.Width + 111), Is.EqualTo(Color.Red));
            Assert.That(SEntMan.GetComponent<WhiteboardComponent>(target).LastEraser, Is.EqualTo(SPlayer));
        });
        await Client.WaitAssertion(() =>
        {
            var image = CEntMan.GetComponent<PaintSurfaceComponent>(ToClient(STarget!.Value)).Image!;
            Assert.That(image.Pixels[29 * image.Width + 109], Is.Zero);
            Assert.That(image.GetPixel(29 * image.Width + 111), Is.EqualTo(Color.Red));
        });
        await CloseBui(WhiteboardUiKey.Key);
    }

    [Test]
    public async Task StrokeOutsideBoardDoesNotDrawAlongEdge()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await PlaceInHands("ArcaneWhiteboardMarker");
        await Interact();
        await Pair.RunUntilSynced();
        await SendBui(WhiteboardUiKey.Key, Stroke((3, 4), (3, -3), (70, -3)));
        await Server.WaitAssertion(() =>
        {
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(STarget!.Value).Image!;
            Assert.That(image.Pixels.Count(pixel => pixel != 0), Is.EqualTo(5));
            Assert.That(image.GetPixel(3), Is.EqualTo(Color.Red));
            Assert.That(image.Pixels[31], Is.Zero);
        });
        await CloseBui(WhiteboardUiKey.Key);
    }

    [Test]
    public async Task FullPaletteReclaimsUnusedColorsAndResetsWhenEmpty()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        var retained = Color.FromHex("#F00000");
        var fresh = Color.FromHex("#00B633");
        await Server.WaitPost(() =>
        {
            var target = STarget!.Value;
            var surface = SEntMan.GetComponent<PaintSurfaceComponent>(target);
            var image = new PaintImage(surface.Size.X, surface.Size.Y, surface.Background);
            for (var index = 1; index < PaintImage.MaxPaletteSize; index++)
                image.Palette.Add(new Color((byte) index, (byte) 0, (byte) 0, (byte) 255));
            image.Pixels[0] = 240;
            Assert.That(SEntMan.System<Content.Arcane.Server.Paint.PaintSurfaceSystem>()
                .SetImage((target, surface), image), Is.True);
        });

        await PlaceInHands("ArcaneWhiteboardMarker");
        await Interact();
        await Pair.RunUntilSynced();
        await SendBui(WhiteboardUiKey.Key, new WhiteboardStrokeMessage(fresh, [(1, 0)]));
        await Client.WaitAssertion(() =>
        {
            var image = CEntMan.GetComponent<PaintSurfaceComponent>(ToClient(STarget!.Value)).Image!;
            Assert.That(image.GetPixel(0), Is.EqualTo(retained));
            Assert.That(image.GetPixel(1), Is.EqualTo(fresh));
            Assert.That(image.Palette.Count, Is.EqualTo(3));
        });

        await SendBui(WhiteboardUiKey.Key, new WhiteboardStrokeMessage(fresh, [(0, 0), (1, 0)], true));
        await Server.WaitAssertion(() =>
        {
            var target = STarget!.Value;
            Assert.That(SEntMan.GetComponent<PaintSurfaceComponent>(target).Image!.Palette, Has.Count.EqualTo(1));
            Assert.That(SEntMan.GetComponent<WhiteboardComponent>(target).SavedPixels, Is.Null);
        });
        await CloseBui(WhiteboardUiKey.Key);
    }

    [Test]
    public async Task PaperDoesNotAttachToTheBoard()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        var paper = ToServer(await PlaceInHands("PaperOffice"));
        await Interact();
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(paper));
            Assert.That(SUiSys.IsUiOpen(STarget!.Value, WhiteboardUiKey.Key, SPlayer), Is.False);
        });
    }

    [Test]
    public void StrokeQueueRetainsPacketsUntilTheSharedRateAllowsSending()
    {
        var sender = new WhiteboardStrokeSendSystem();
        var first = new Queue<WhiteboardStrokeMessage>();
        var second = new Queue<WhiteboardStrokeMessage>();
        var sent = new List<WhiteboardStrokeMessage>();
        var start = Stroke((1, 0));
        var end = Stroke((1, 0), (2, 0));
        var otherBoard = Stroke((3, 0));
        first.Enqueue(start);
        first.Enqueue(end);
        second.Enqueue(otherBoard);

        Assert.That(sender.TrySend(first, TimeSpan.Zero, sent.Add), Is.True);
        Assert.That(sender.TrySend(first, TimeSpan.FromMilliseconds(1), sent.Add), Is.False);
        Assert.That(sender.TrySend(second, TimeSpan.FromMilliseconds(1), sent.Add), Is.False);
        Assert.That(first.Peek(), Is.SameAs(end));
        Assert.That(second.Peek(), Is.SameAs(otherBoard));
        Assert.That(sender.TrySend(first, TimeSpan.FromMilliseconds(55), sent.Add), Is.True);
        Assert.That(sender.TrySend(second, TimeSpan.FromMilliseconds(110), sent.Add), Is.True);
        Assert.That(sent, Is.EqualTo(new[] { start, end, otherBoard }));
    }

    [Test]
    public async Task ReplacingSurfaceImagePersistsWithoutAnyDrawing()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await Server.WaitAssertion(() =>
        {
            var target = STarget!.Value;
            var surface = SEntMan.GetComponent<PaintSurfaceComponent>(target);
            var board = SEntMan.GetComponent<WhiteboardComponent>(target);
            var paint = SEntMan.System<Content.Arcane.Server.Paint.PaintSurfaceSystem>();
            var image = new PaintImage(surface.Size.X, surface.Size.Y, surface.Background);
            image.Pixels[2] = image.FindOrAddColor(Color.Blue, out _);
            Assert.That(paint.SetImage((target, surface), image), Is.True);
            Assert.That(board.SavedPixels, Is.EqualTo(image.Pixels));
            Assert.That(board.SavedPalette, Is.EqualTo(image.Palette));

            var loader = SEntMan.System<MapLoaderSystem>();
            using var output = new StringWriter();
            Assert.That(loader.TrySaveEntity(target, output), Is.True);
            using var input = new StringReader(output.ToString());
            Assert.That(loader.TryLoadEntity(input, "saved imported drawing", out var loaded), Is.True);
            var uid = loaded!.Value.Owner;
            Assert.That(SEntMan.GetComponent<PaintSurfaceComponent>(uid).Image!.GetPixel(2), Is.EqualTo(Color.Blue));
            SEntMan.DeleteEntity(uid);

            var blank = new PaintImage(surface.Size.X, surface.Size.Y, surface.Background);
            Assert.That(paint.SetImage((target, surface), blank), Is.True);
            Assert.That(board.SavedPixels, Is.Null);
            Assert.That(board.SavedPalette, Is.Null);
        });
    }

    [Test]
    public async Task SavedPixelsWithMismatchedSizeAreNotRestored()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await Server.WaitAssertion(() =>
        {
            var target = STarget!.Value;
            var surface = SEntMan.GetComponent<PaintSurfaceComponent>(target);
            var board = SEntMan.GetComponent<WhiteboardComponent>(target);
            // The unreleased 56 x 15 format must not be interpreted as a full-size canvas.
            board.SavedPixels = new byte[56 * 15];
            board.SavedPixels[0] = 1;
            board.SavedPalette = [PaintImage.Quantize(surface.Background), Color.Red];

            var loader = SEntMan.System<MapLoaderSystem>();
            using var output = new StringWriter();
            Assert.That(loader.TrySaveEntity(target, output), Is.True);
            using var input = new StringReader(output.ToString());
            Assert.That(loader.TryLoadEntity(input, "saved drawing of the wrong size", out var loaded), Is.True);
            var uid = loaded!.Value.Owner;
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(uid).Image!;
            Assert.That(image.Size, Is.EqualTo(surface.Size));
            Assert.That(image.Pixels, Is.All.EqualTo((byte) 0));
            SEntMan.DeleteEntity(uid);
        });
    }

    [Test]
    public async Task DrawingSurvivesRotationAndEntitySave()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await PlaceInHands("ArcaneWhiteboardMarker");
        await Interact();
        await Pair.RunUntilSynced();
        await SendBui(WhiteboardUiKey.Key, Stroke((4, 3), (9, 3)));
        await CloseBui(WhiteboardUiKey.Key);

        await Server.WaitAssertion(() =>
        {
            var target = STarget!.Value;
            var transform = SEntMan.System<SharedTransformSystem>();
            transform.SetLocalRotation(target, Angle.FromDegrees(90));
            var original = SEntMan.GetComponent<PaintSurfaceComponent>(target).Image!;
            Assert.That(original.GetPixel(original.Width * 3 + 5), Is.EqualTo(Color.Red));

            var loader = SEntMan.System<MapLoaderSystem>();
            using var output = new StringWriter();
            Assert.That(loader.TrySaveEntity(target, output), Is.True);
            using var input = new StringReader(output.ToString());
            Assert.That(loader.TryLoadEntity(input, "saved whiteboard", out var loaded), Is.True);
            var uid = loaded!.Value.Owner;
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(uid).Image!;
            Assert.That(image.GetPixel(image.Width * 3 + 5), Is.EqualTo(Color.Red));
            SEntMan.DeleteEntity(uid);
        });
    }

    [Test]
    public async Task RejectsExcessStrokeMessages()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await PlaceInHands("ArcaneWhiteboardMarker");
        await Interact();
        await Pair.RunUntilSynced();
        Assert.That(TryGetBui(WhiteboardUiKey.Key, out var bui), Is.True);
        await Client.WaitPost(() =>
        {
            for (var i = 0; i < 24; i++)
                bui!.SendMessage(Stroke((3, 3)));
            bui!.SendMessage(Stroke((7, 5)));
        });
        await RunTicks(15);
        await Server.WaitAssertion(() =>
        {
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(STarget!.Value).Image!;
            Assert.That(image.GetPixel(image.Width * 3 + 3), Is.EqualTo(Color.Red));
            Assert.That(image.Pixels[image.Width * 5 + 7], Is.Zero);
        });
        await CloseBui(WhiteboardUiKey.Key);
    }

    [TestCase(0, 0, false, 0, 0)]
    [TestCase(1, 0, false, 1, 0)]
    [TestCase(3, 0, true, 1, 0)]
    [TestCase(3, 1, true, 1, 0.1)]
    [TestCase(3, 4, false, 3, 4)]
    public async Task RagWipeCostsReagentsAndKeepsAuthorsSeparate(
        double water, double ethanol, bool cleared, double waterLeft, double ethanolLeft)
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await PlaceInHands("ArcaneWhiteboardMarker");
        await Interact();
        await Pair.RunUntilSynced();
        await SendBui(WhiteboardUiKey.Key, Stroke((1, 1)));
        await CloseBui(WhiteboardUiKey.Key);

        var rag = ToServer(await PlaceInHands("RagItem"));
        await Server.WaitPost(() =>
        {
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(rag, "absorbed", out var container, out _), Is.True);
            if (water > 0)
                Assert.That(solutions.TryAddReagent(container!.Value, "Water", FixedPoint2.New(water)), Is.True);
            if (ethanol > 0)
                Assert.That(solutions.TryAddReagent(container!.Value, "Ethanol", FixedPoint2.New(ethanol)), Is.True);
        });
        await Interact();
        await Server.WaitAssertion(() =>
        {
            var target = STarget!.Value;
            var board = SEntMan.GetComponent<WhiteboardComponent>(target);
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(target).Image!;
            Assert.That(image.Pixels.All(pixel => pixel == 0), Is.EqualTo(cleared));
            Assert.That(board.LastPainter, Is.EqualTo(SPlayer));
            if (cleared)
                Assert.That(board.LastEraser, Is.EqualTo(SPlayer));
            else
                Assert.That(board.LastEraser, Is.Null);

            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(rag, "absorbed", out _, out var solution), Is.True);
            Assert.That(solution!.GetTotalPrototypeQuantity("Water"), Is.EqualTo(FixedPoint2.New(waterLeft)));
            Assert.That(solution.GetTotalPrototypeQuantity("Ethanol"), Is.EqualTo(FixedPoint2.New(ethanolLeft)));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RestoredWindowPositionFitsViewport(bool outsideViewport)
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await Interact();
        await Pair.RunUntilSynced();

        var savedPosition = Vector2.Zero;
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<WhiteboardWindow>(out var window), Is.True);
            var viewport = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Size;
            Assert.That(viewport.X, Is.GreaterThan(0));
            Assert.That(viewport.Y, Is.GreaterThan(0));
            var maxPosition = Vector2.Max(viewport - window!.SetSize, Vector2.Zero);
            var position = outsideViewport ? viewport + Vector2.One : maxPosition / 3f;
            LayoutContainer.SetPosition(window, position);
            window.Close();
        });
        await RunTicks(15);
        await Client.WaitAssertion(() =>
        {
            var ui = CEntMan.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryGetPosition(ToClient(STarget!.Value), WhiteboardUiKey.Key, out savedPosition), Is.True);
        });
        await Interact();
        await Pair.RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<WhiteboardWindow>(out var window), Is.True);
            var viewport = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Size;
            var maxPosition = Vector2.Max(viewport - window!.SetSize, Vector2.Zero);
            var expected = outsideViewport ? maxPosition : savedPosition;
            // Layout can round fractional coordinates when converting through physical pixels.
            Assert.That(Vector2.Distance(window.Position, expected), Is.LessThan(0.5f));
        });
        await CloseBui(WhiteboardUiKey.Key);
    }

    [Test]
    public async Task ClosingWindowDrainsQueuedStrokesBeforeClosingBui()
    {
        var (window, bui, sender) = await QueueStrokesAfterFirstSend();
        await Client.WaitAssertion(() =>
        {
            Assert.That(bui.PendingStrokePackets, Is.EqualTo(2));
            window.Close();
            Assert.That(window.IsOpen, Is.False);
            Assert.That(bui.IsOpened, Is.True);
            Assert.That(bui.PendingStrokePackets, Is.EqualTo(2));
        });

        await AdvanceStrokeSendTime(sender);
        await Client.WaitAssertion(() =>
        {
            Assert.That(bui.IsOpened, Is.True);
            Assert.That(bui.PendingStrokePackets, Is.EqualTo(1));
        });
        await AdvanceStrokeSendTime(sender);

        await Server.WaitAssertion(() =>
        {
            var target = STarget!.Value;
            Assert.That(SUiSys.IsUiOpen(target, WhiteboardUiKey.Key, SPlayer), Is.False);
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(target).Image!;
            Assert.That(image.Pixels[10 * image.Width + 10], Is.Not.Zero);
            Assert.That(image.Pixels[10 * image.Width + 20], Is.Not.Zero);
            Assert.That(image.Pixels[10 * image.Width + 30], Is.Not.Zero);
        });

        await Interact();
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<WhiteboardWindow>(out _), Is.True);
            var image = CEntMan.GetComponent<PaintSurfaceComponent>(ToClient(STarget!.Value)).Image!;
            Assert.That(image.Pixels[10 * image.Width + 10], Is.Not.Zero);
            Assert.That(image.Pixels[10 * image.Width + 20], Is.Not.Zero);
            Assert.That(image.Pixels[10 * image.Width + 30], Is.Not.Zero);
        });
        await CloseBui(WhiteboardUiKey.Key);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task InteractingDuringCloseReopensEditorAndRetainsQueuedStrokes(bool activate)
    {
        var (window, bui, sender) = await QueueStrokesAfterFirstSend();
        await Client.WaitAssertion(() =>
        {
            Assert.That(bui.PendingStrokePackets, Is.EqualTo(2));
            window.Close();
            Assert.That(window.IsOpen, Is.False);
            Assert.That(bui.IsOpened, Is.True);
        });

        async Task InteractWithBoard()
        {
            if (activate)
                await Activate();
            else
                await Interact();
            await RunTicks(15);
        }

        await InteractWithBoard();
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<WhiteboardWindow>(out var reopened), Is.True);
            Assert.That(reopened, Is.SameAs(window));
            Assert.That(bui.PendingStrokePackets, Is.EqualTo(2));
        });

        await AdvanceStrokeSendTime(sender);
        await AdvanceStrokeSendTime(sender);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SUiSys.IsUiOpen(STarget!.Value, WhiteboardUiKey.Key, SPlayer), Is.True);
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(STarget.Value).Image!;
            Assert.That(image.Pixels[10 * image.Width + 20], Is.Not.Zero);
            Assert.That(image.Pixels[10 * image.Width + 30], Is.Not.Zero);
        });

        // The same interaction with a visible editor just brings it forward.
        await InteractWithBoard();
        await Client.WaitAssertion(() => Assert.That(window.IsOpen, Is.True));
        await CloseBui(WhiteboardUiKey.Key);
    }

    [Test]
    public async Task ForcedCloseDropsQueuedStrokesWithoutSending()
    {
        var (window, bui, sender) = await QueueStrokesAfterFirstSend();
        await Client.WaitAssertion(() =>
        {
            Assert.That(bui.PendingStrokePackets, Is.EqualTo(2));
            Assert.That(window.IsOpen, Is.True);
        });
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(20, 0));
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, coords);
        });
        await RunTicks(15);
        await Client.WaitAssertion(() =>
        {
            Assert.That(window.IsOpen, Is.False);
            Assert.That(TryGetBui(WhiteboardUiKey.Key, out _, shouldSucceed: false), Is.False);
            Assert.That(bui.PendingStrokePackets, Is.Zero);
        });
        await AdvanceStrokeSendTime(sender);

        await Server.WaitAssertion(() =>
        {
            var target = STarget!.Value;
            Assert.That(SUiSys.IsUiOpen(target, WhiteboardUiKey.Key, SPlayer), Is.False);
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(target).Image!;
            Assert.That(image.Pixels[10 * image.Width + 10], Is.Not.Zero);
            Assert.That(image.Pixels[10 * image.Width + 20], Is.Zero);
            Assert.That(image.Pixels[10 * image.Width + 30], Is.Zero);
        });

        await Server.WaitPost(() =>
            SEntMan.System<SharedTransformSystem>().SetCoordinates(SPlayer, SEntMan.GetCoordinates(PlayerCoords)));
        await Pair.RunUntilSynced();
        await Interact();
        await Pair.RunUntilSynced();
        await AdvanceStrokeSendTime(sender);

        await Server.WaitAssertion(() =>
        {
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(STarget!.Value).Image!;
            Assert.That(image.Pixels[10 * image.Width + 20], Is.Zero);
            Assert.That(image.Pixels[10 * image.Width + 30], Is.Zero);
        });
        await CloseBui(WhiteboardUiKey.Key);
    }

    private async Task<(WhiteboardWindow Window, WhiteboardBoundUserInterface Bui, WhiteboardStrokeSendSystem Sender)>
        QueueStrokesAfterFirstSend()
    {
        await SpawnTarget("ArcanePortableWhiteboard");
        await PlaceInHands("ArcaneWhiteboardMarker");
        await Interact();
        await Pair.RunUntilSynced();

        WhiteboardWindow? window = null;
        WhiteboardBoundUserInterface? bui = null;
        WhiteboardStrokeSendSystem? sender = null;
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow(out window), Is.True);
            Assert.That(TryGetBui(WhiteboardUiKey.Key, out var active), Is.True);
            bui = (WhiteboardBoundUserInterface) active!;
            sender = _controlledSender = CEntMan.System<WhiteboardStrokeSendSystem>();
            sender.SendTimeOverride = Client.Timing.RealTime;
        });

        await ClickCanvasPixel(window!.Canvas, (10, 10));
        await RunTicks(15);
        await Server.WaitAssertion(() =>
        {
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(STarget!.Value).Image!;
            Assert.That(image.Pixels[10 * image.Width + 10], Is.Not.Zero);
        });
        await ClickCanvasPixel(window.Canvas, (20, 10));
        await ClickCanvasPixel(window.Canvas, (30, 10));
        return (window, bui!, sender!);
    }

    private async Task AdvanceStrokeSendTime(WhiteboardStrokeSendSystem sender)
    {
        await Client.WaitPost(() => sender.SendTimeOverride += TimeSpan.FromSeconds(1));
        await RunTicks(15);
    }

    private async Task ClickCanvasPixel(PaintCanvasControl canvas, Vector2i pixel)
    {
        GUIBoundKeyEventArgs? down = null;
        GUIBoundKeyEventArgs? up = null;
        await Client.WaitPost(() =>
        {
            Assert.That(canvas.PixelSize.X, Is.GreaterThan(0));
            Assert.That(canvas.PixelSize.Y, Is.GreaterThan(0));
            var fit = MathF.Min(canvas.PixelSize.X / (float) canvas.ImageSize.X,
                canvas.PixelSize.Y / (float) canvas.ImageSize.Y);
            var scale = fit >= 1f ? MathF.Floor(fit) : fit;
            var size = new Vector2(canvas.ImageSize.X, canvas.ImageSize.Y) * scale;
            var topLeft = (new Vector2(canvas.PixelSize.X, canvas.PixelSize.Y) - size) / 2f;
            var relativePixelPos = topLeft + new Vector2(pixel.X + 0.5f, pixel.Y + 0.5f) * scale;
            var relativePos = relativePixelPos / canvas.UIScale;
            var screenCoords = new ScreenCoordinates(
                canvas.GlobalPixelPosition + relativePixelPos,
                canvas.Window?.Id ?? default);

            down = new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick,
                BoundKeyState.Down,
                screenCoords,
                default,
                relativePos,
                relativePixelPos);
            up = new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick,
                BoundKeyState.Up,
                screenCoords,
                default,
                relativePos,
                relativePixelPos);
        });

        await Client.DoGuiEvent(canvas, down!);
        await Client.DoGuiEvent(canvas, up!);
    }

    private async Task AssertBlank()
    {
        await Server.WaitAssertion(() =>
        {
            var target = STarget!.Value;
            var image = SEntMan.GetComponent<PaintSurfaceComponent>(target).Image!;
            Assert.That(image.Pixels.All(pixel => pixel == 0), Is.True);
            Assert.That(SEntMan.GetComponent<WhiteboardComponent>(target).LastPainter, Is.Null);
        });
    }

    private static WhiteboardStrokeMessage Stroke(params Vector2i[] points) => new(Color.Red, points);
}
