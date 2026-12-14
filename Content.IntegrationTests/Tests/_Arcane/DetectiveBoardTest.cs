#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Arcane.Client.DetectiveBoard;
using Content.Arcane.Shared.DetectiveBoard;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Hands.Components;
using Content.Shared.Paper;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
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
            Assert.That(data.Cards[1].Position, Is.EqualTo(new Vector2i(1050, 0)));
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
    public async Task CaseFolderUiRequiresHoldingButNotTheActiveHand()
    {
        await SpawnTarget("ArcaneDetectiveCase");
        var folder = STarget!.Value;

        await Server.WaitPost(() =>
        {
            HandSys.AddHand((SPlayer, Hands), "hand_left", HandLocation.Left);
            SUiSys.OpenUi(folder, DetectiveBoardKey.Key, SPlayer);
            Assert.That(SUiSys.IsUiOpen(folder, DetectiveBoardKey.Key, SPlayer), Is.False);
        });

        await Pickup();
        await Server.WaitPost(() => SUiSys.OpenUi(folder, DetectiveBoardKey.Key, SPlayer));
        await Pair.RunUntilSynced();
        await SwapHands();

        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.Not.EqualTo(folder));
            Assert.That(SUiSys.IsUiOpen(folder, DetectiveBoardKey.Key, SPlayer), Is.True);
        });

        await SwapHands();
        await Drop();
        await Server.WaitAssertion(() =>
            Assert.That(SUiSys.IsUiOpen(folder, DetectiveBoardKey.Key, SPlayer), Is.False));
    }

    [Test]
    public async Task BoardLetsYouStartAnotherCaseAfterTakingItsLastFolder()
    {
        await SpawnTarget("ArcaneDetectiveBoard");
        var board = STarget!.Value;

        await Interact();
        await RunTicks(45);
        await Client.WaitAssertion(AssertCanStartCase);

        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.NewCase, text: "First"));
        var first = NetEntity.Invalid;
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(board, DetectiveBoardComponent.CasesContainer, out var cases), Is.True);
            Assert.That(cases!.ContainedEntities, Has.Count.EqualTo(1));
            first = SEntMan.GetNetEntity(cases.ContainedEntities[0]);
        });

        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.TakeCase, first));
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(board, DetectiveBoardComponent.CasesContainer, out var cases), Is.True);
            Assert.That(cases!.ContainedEntities, Is.Empty);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(SEntMan.GetEntity(first)));
        });
        await Client.WaitAssertion(AssertCanStartCase);

        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.NewCase, text: "Second"));
        var second = NetEntity.Invalid;
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(board, DetectiveBoardComponent.CasesContainer, out var cases), Is.True);
            Assert.That(cases!.ContainedEntities, Has.Count.EqualTo(1));
            var folder = cases.ContainedEntities[0];
            second = SEntMan.GetNetEntity(folder);
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(SEntMan.GetComponent<DetectiveCaseComponent>(folder).Title, Is.EqualTo("Second"));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(folder).EntityName, Is.EqualTo("Second"));
        });

        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Rename, second, text: "  "));
        await Server.WaitAssertion(() =>
        {
            var folder = SEntMan.GetEntity(second);
            Assert.That(SEntMan.GetComponent<DetectiveCaseComponent>(folder).Title, Is.Empty);
            var metadata = SEntMan.GetComponent<MetaDataComponent>(folder);
            Assert.That(metadata.EntityName, Is.Not.Empty);
            Assert.That(metadata.EntityName, Is.EqualTo(metadata.EntityPrototype!.Name));
        });

        void AssertCanStartCase()
        {
            Assert.That(TryFindWindow<DetectiveBoardWindow>(out var window), Is.True);
            var button = Buttons(window!).Single(x => x.Name == "NewCaseButton");
            Assert.That(button.Visible, Is.True);
            Assert.That(button.Disabled, Is.False);
        }

        static IEnumerable<Button> Buttons(Control control)
        {
            foreach (var child in control.Children)
            {
                if (child is Button button)
                    yield return button;

                foreach (var descendant in Buttons(child))
                    yield return descendant;
            }
        }
    }

    [Test]
    public async Task EvidenceTitleIsSavedOnTheCardAndCanBeReset()
    {
        await SpawnTarget("ArcaneDetectiveBoard");
        var board = STarget!.Value;
        await Server.WaitPost(() => SUiSys.OpenUi(board, DetectiveBoardKey.Key, SPlayer));
        await Pair.RunUntilSynced();
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.NewCase, text: "Titles"));

        var folder = EntityUid.Invalid;
        var netFolder = NetEntity.Invalid;
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(board, DetectiveBoardComponent.CasesContainer, out var cases), Is.True);
            Assert.That(cases!.ContainedEntities, Has.Count.EqualTo(1));
            folder = cases.ContainedEntities[0];
            netFolder = SEntMan.GetNetEntity(folder);
        });

        var item = ToServer(await PlaceInHands("ForensicReportPaper"));
        var originalName = SEntMan.GetComponent<MetaDataComponent>(item).EntityName;
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.AttachHeld, netFolder));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.RenameCard, netFolder, 1,
            text: "  Main lab report  "));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.RenameCard, netFolder, 1,
            text: new string('x', DetectiveBoardRules.TitleLimit + 1)));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.RenameCard, netFolder, 1,
            text: "Bad\nName"));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.TakeCase, netFolder));

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DetectiveCaseComponent>(folder).Cards[1].CustomTitle, Is.EqualTo("Main lab report"));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(item).EntityName, Is.EqualTo(originalName));
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(folder));
            SUiSys.OpenUi(folder, DetectiveBoardKey.Key, SPlayer);
        });
        await Pair.RunUntilSynced();
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.RenameCard, netFolder, 1,
            text: ""), target: netFolder);
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Remove, netFolder, 1),
            target: netFolder);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DetectiveCaseComponent>(folder).Cards[1].CustomTitle,
                Is.EqualTo("Main lab report"));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(item).EntityName, Is.EqualTo(originalName));
        });

        await Interact();
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.RenameCard, netFolder, 1,
            text: ""));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<DetectiveCaseComponent>(folder).Cards[1].CustomTitle, Is.Empty);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(item).EntityName, Is.EqualTo(originalName));
        });
    }

    [Test]
    public async Task ClosingCaseSealsItsContentsButKeepsTheFolderTransferable()
    {
        await SpawnTarget("ArcaneDetectiveBoard");
        var board = STarget!.Value;
        await Server.WaitPost(() => SUiSys.OpenUi(board, DetectiveBoardKey.Key, SPlayer));
        await Pair.RunUntilSynced();
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.NewCase, text: "Archive"));

        var folder = EntityUid.Invalid;
        var netFolder = NetEntity.Invalid;
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(board, DetectiveBoardComponent.CasesContainer, out var cases), Is.True);
            Assert.That(cases!.ContainedEntities, Has.Count.EqualTo(1));
            folder = cases.ContainedEntities[0];
            netFolder = SEntMan.GetNetEntity(folder);
        });

        var report = ToServer(await PlaceInHands("ForensicReportPaper"));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.AttachHeld, netFolder));
        var sheet = ToServer(await PlaceInHands("PaperOffice"));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.AttachHeld, netFolder));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.DeleteCase, netFolder));

        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Rename, netFolder,
            text: "Should not rename"));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Note, netFolder,
            text: "Should not write"));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.TakeBlank, netFolder));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Remove, netFolder, 1));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Resize, netFolder, 1,
            position: new Vector2i(250, 250), size: new Vector2i(300, 300)));

        var other = ToServer(await PlaceInHands("ForensicReportPaper"));
        await Interact();
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.AttachHeld, netFolder));
        await Server.WaitAssertion(() => Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(other)));
        await Drop();

        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.TakeCase, netFolder));
        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(folder));
            var data = SEntMan.GetComponent<DetectiveCaseComponent>(folder);
            Assert.That(data.Sealed, Is.True);
            Assert.That(data.Title, Is.EqualTo("Archive"));
            Assert.That(data.Cards, Has.Count.EqualTo(1));
            Assert.That(data.Cards[1].Position, Is.EqualTo(new Vector2i(12, 12)));
            Assert.That(data.Cards[1].Size, Is.EqualTo(DetectiveBoardRules.CardSize));
            Assert.That(SEntMan.GetComponent<PaperComponent>(sheet).Content, Is.Empty);

            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(folder, DetectiveCaseComponent.EvidenceContainer, out var evidence), Is.True);
            Assert.That(evidence!.ContainedEntities, Is.EquivalentTo(new[] { report, sheet }));
        });
    }

    [Test]
    public async Task ThreadKeepsTheChosenPinsAndUnlinksByCardPair()
    {
        await SpawnTarget("ArcaneDetectiveBoard");
        var board = STarget!.Value;
        await Server.WaitPost(() => SUiSys.OpenUi(board, DetectiveBoardKey.Key, SPlayer));
        await Pair.RunUntilSynced();
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.NewCase, text: "Thread"));

        var folder = EntityUid.Invalid;
        var netFolder = NetEntity.Invalid;
        await Server.WaitAssertion(() =>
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

        // Start on card 2's right pin, finish on card 1's left pin, then try
        // another pair of pins on the same cards. Only the first link survives.
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Link, netFolder, 2, 1,
            firstRight: true, secondRight: false));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Link, netFolder, 1, 2,
            firstRight: true, secondRight: false));
        await Server.WaitAssertion(() =>
        {
            var links = SEntMan.GetComponent<DetectiveCaseComponent>(folder).Links;
            Assert.That(links, Has.Count.EqualTo(1));
            Assert.That((links[0].First, links[0].Second, links[0].FirstRight, links[0].SecondRight),
                Is.EqualTo((1, 2, false, true)));
        });

        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Unlink, netFolder, 2, 1,
            firstRight: false, secondRight: true));
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<DetectiveCaseComponent>(folder).Links, Is.Empty));
    }

    [Test]
    public async Task CardResizeIsBoundedAndFollowsTheCaseFolder()
    {
        await SpawnTarget("ArcaneDetectiveBoard");
        var board = STarget!.Value;
        await Server.WaitPost(() => SUiSys.OpenUi(board, DetectiveBoardKey.Key, SPlayer));
        await Pair.RunUntilSynced();
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.NewCase, text: "Resize"));

        var folder = EntityUid.Invalid;
        var netFolder = NetEntity.Invalid;
        await Server.WaitAssertion(() =>
        {
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(board, DetectiveBoardComponent.CasesContainer, out var cases), Is.True);
            Assert.That(cases!.ContainedEntities, Has.Count.EqualTo(1));
            folder = cases.ContainedEntities[0];
            netFolder = SEntMan.GetNetEntity(folder);
        });

        await PlaceInHands("ForensicReportPaper");
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.AttachHeld, netFolder));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Resize, netFolder, 1,
            position: new Vector2i(12, 12), size: new Vector2i(900, 900)));

        await PlaceInHands("ForensicReportPaper");
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.AttachHeld, netFolder));
        await Server.WaitAssertion(() =>
        {
            var cards = SEntMan.GetComponent<DetectiveCaseComponent>(folder).Cards;
            Assert.That(cards[1].Size, Is.EqualTo(new Vector2i(450, 300)));
            Assert.That(cards[2].Size, Is.EqualTo(new Vector2i(150, 100)));
            // The first three normal column slots overlap the enlarged first card.
            Assert.That(cards[2].Position, Is.EqualTo(new Vector2i(537, 12)));
        });

        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Move, netFolder, 1,
            position: new Vector2i(8500, 8500)));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.Resize, netFolder, 2,
            position: new Vector2i(8500, -3), size: new Vector2i(5, 5)));
        await SendBui(DetectiveBoardKey.Key, new DetectiveBoardCommandMessage(DetectiveCommand.TakeCase, netFolder));

        await Server.WaitAssertion(() =>
        {
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(folder));
            var cards = SEntMan.GetComponent<DetectiveCaseComponent>(folder).Cards;
            Assert.That(cards[1].Position, Is.EqualTo(new Vector2i(750, 420)));
            Assert.That(cards[1].Size, Is.EqualTo(new Vector2i(450, 300)));
            Assert.That(cards[2].Position, Is.EqualTo(new Vector2i(1095, 0)));
            Assert.That(cards[2].Size, Is.EqualTo(new Vector2i(105, 70)));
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
