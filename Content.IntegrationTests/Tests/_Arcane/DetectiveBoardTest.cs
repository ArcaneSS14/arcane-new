#nullable enable
using Content.Arcane.Shared.DetectiveBoard;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Paper;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class DetectiveBoardTest : InteractionTest
{
    [Test]
    public async Task CaseFolderKeepsOriginalEvidenceLayoutAndLinksWhenTaken()
    {
        await SpawnTarget("ArcaneDetectiveBoard");
        var board = STarget!.Value;
        await Server.WaitPost(() => SUiSys.OpenUi(board, DetectiveBoardKey.Key, SPlayer));
        await Pair.RunUntilSynced();
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.NewCase, text: "Incident 42"));

        var folder = EntityUid.Invalid;
        var netFolder = NetEntity.Invalid;
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(board, DetectiveBoardComponent.CasesContainer, out var cases), Is.True);
            Assert.That(cases!.ContainedEntities, Has.Count.EqualTo(1));
            folder = cases.ContainedEntities[0];
            netFolder = SEntMan.GetNetEntity(folder);
            Assert.That(SEntMan.GetComponent<DetectiveCaseComponent>(folder).Title, Is.EqualTo("Incident 42"));
        });

        var report = ToServer(await PlaceInHands("ForensicReportPaper"));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.AttachHeld, netFolder));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Note, netFolder, text: "No paper."));
        var sheet = ToServer(await PlaceInHands("PaperOffice"));
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(folder, DetectiveCaseComponent.EvidenceContainer, out var evidence), Is.True);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(sheet));
            Assert.That(HandSys.CanDrop(SPlayer, sheet), Is.True);
            Assert.That(containers.CanInsert(sheet, evidence!), Is.True);
        });
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.AttachHeld, netFolder));
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(folder, DetectiveCaseComponent.EvidenceContainer, out var evidence), Is.True);
            Assert.That(evidence!.ContainedEntities, Is.EquivalentTo(new[] { report, sheet }));
            Assert.That(SEntMan.GetComponent<DetectiveCaseComponent>(folder).Cards, Has.Count.EqualTo(1));
        });
        await Server.WaitPost(() => SEntMan.EnsureComponent<BlockWritingComponent>(SPlayer));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Note, netFolder, text: "Cannot write."));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<PaperComponent>(sheet).Content, Is.Empty);
            Assert.That(SEntMan.GetComponent<DetectiveCaseComponent>(folder).Cards, Has.Count.EqualTo(1));
            SEntMan.RemoveComponent<BlockWritingComponent>(SPlayer);
        });

        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Note, netFolder, text: "[bold]Check locker.[/bold]"));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Link, netFolder, 1, 2));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Link, netFolder, 2, 1));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Link, netFolder, 1, 500));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Move, netFolder, 1,
            position: new Vector2i(8500, -3)));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.TakeCase, netFolder));

        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            var data = SEntMan.GetComponent<DetectiveCaseComponent>(folder);
            Assert.That(data.Cards[1].Position, Is.EqualTo(DetectiveBoardRules.Clamp(new Vector2i(8500, -3))));
            Assert.That(data.Links, Has.Count.EqualTo(1));
            Assert.That(data.Cards, Has.Count.EqualTo(2));
            Assert.That(data.Cards[1].Item, Is.EqualTo(report));
            Assert.That(data.Cards[2].Item, Is.EqualTo(sheet));
            Assert.That(data.Cards[2].IsNote, Is.True);
            Assert.That(SEntMan.GetComponent<PaperComponent>(sheet).Content, Is.EqualTo("[bold]Check locker.[/bold]"));
            Assert.That(containers.TryGetContainer(folder, DetectiveCaseComponent.EvidenceContainer, out var evidence), Is.True);
            Assert.That(evidence!.ContainedEntities, Is.EquivalentTo(new[] { report, sheet }));
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(folder));
            Assert.That(containers.TryGetContainer(board, DetectiveBoardComponent.CasesContainer, out var cases), Is.True);
            Assert.That(cases!.ContainedEntities, Is.Empty);

            SEntMan.DeleteEntity(folder);
            Assert.That(SEntMan.EntityExists(report), Is.True);
            Assert.That(containers.TryGetContainingContainer(report, out var remaining) &&
                        remaining.ID == DetectiveCaseComponent.EvidenceContainer, Is.False);
        });
    }

    [Test]
    public async Task AttachingAfterRemovalUsesAnUnoccupiedPosition()
    {
        await SpawnTarget("ArcaneDetectiveBoard");
        var board = STarget!.Value;
        await Server.WaitPost(() => SUiSys.OpenUi(board, DetectiveBoardKey.Key, SPlayer));
        await Pair.RunUntilSynced();
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.NewCase, text: "Placement"));

        var folder = EntityUid.Invalid;
        var netFolder = NetEntity.Invalid;
        await Server.WaitPost(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(board, DetectiveBoardComponent.CasesContainer, out var cases), Is.True);
            Assert.That(cases!.ContainedEntities, Has.Count.EqualTo(1));
            folder = cases.ContainedEntities[0];
            netFolder = SEntMan.GetNetEntity(folder);
        });

        await PlaceInHands("ForensicReportPaper");
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.AttachHeld, netFolder));
        await PlaceInHands("ForensicReportPaper");
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.AttachHeld, netFolder));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Remove, netFolder, 1));
        await PlaceInHands("ForensicReportPaper");
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.AttachHeld, netFolder));

        await Server.WaitAssertion(() =>
        {
            var cards = SEntMan.GetComponent<DetectiveCaseComponent>(folder).Cards;
            Assert.That(cards.Keys, Is.EquivalentTo(new[] { 2, 3 }));
            var delta = cards[2].Position - cards[3].Position;
            var size = DetectiveBoardRules.CardSize;
            Assert.That(Math.Abs(delta.X) >= size.X || Math.Abs(delta.Y) >= size.Y, Is.True);
        });
    }
}
