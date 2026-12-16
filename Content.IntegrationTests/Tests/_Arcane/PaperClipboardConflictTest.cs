#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using static Content.Shared.Paper.PaperComponent;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class PaperClipboardConflictTest : InteractionTest
{
    [Test]
    public async Task OutdatedDraftDoesNotReplaceNewerSavedText()
    {
        const string baseline = "Original shift report";
        const string newer = "Updated shift report";
        const string draft = "Notes from the earlier draft";
        const string reconciled = "Updated shift report with reviewed notes";

        await SpawnTarget("Paper");
        await PlaceInHands("Pen");
        await Server.WaitPost(() => SEntMan.System<PaperSystem>().SetContent(STarget!.Value, baseline));
        await Activate();
        await Pair.RunUntilSynced();
        var draftRevision = await ReadRevision(baseline);

        // A second editor's text is committed to this original while the first is still drafting.
        await Server.WaitPost(() => SEntMan.System<PaperSystem>().SetContent(STarget!.Value, newer));
        await Pair.RunUntilSynced();
        var latestRevision = await ReadRevision(newer);
        Assert.That(latestRevision, Is.Not.EqualTo(draftRevision));

        await SendBui(PaperUiKey.Key, new PaperInputTextMessage(draft, Guid.NewGuid(), draftRevision));
        Assert.That(await ReadRevision(newer), Is.EqualTo(latestRevision));

        var save = new PaperInputTextMessage(reconciled, Guid.NewGuid(), latestRevision);
        await SendBui(PaperUiKey.Key, save);
        var acceptedRevision = await ReadRevision(reconciled);
        Assert.That(acceptedRevision, Is.Not.EqualTo(latestRevision));
        await SendBui(PaperUiKey.Key, new PaperInputTextMessage(reconciled, save.SaveId, latestRevision));
        Assert.That(await ReadRevision(reconciled), Is.EqualTo(acceptedRevision));
        await CloseBui(PaperUiKey.Key);

        async Task<uint> ReadRevision(string expected)
        {
            uint revision = 0;
            await Server.WaitAssertion(() =>
            {
                var paper = SEntMan.GetComponent<PaperComponent>(STarget!.Value);
                Assert.That(paper.Content, Is.EqualTo(expected));
                Assert.That(SUiSys.TryGetUiState<PaperBoundUserInterfaceState>(STarget.Value, PaperUiKey.Key, out var state), Is.True);
                Assert.That(state!.ContentRevision, Is.EqualTo(paper.ContentRevision));
                revision = state.ContentRevision;
            });
            return revision;
        }
    }
}
