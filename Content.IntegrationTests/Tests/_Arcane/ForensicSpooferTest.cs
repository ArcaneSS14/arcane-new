using System.Linq;
using Content.Arcane.Client.Forensics;
using Content.Arcane.Server.Forensics;
using Content.Arcane.Shared.Forensics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Arcane.Forensics;
using Content.Shared.Forensics.Components;
using Content.Shared.Paper;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ForensicSpooferTest : InteractionTest
{
    [Test]
    public async Task CopiesOnlyExistingTraceAndNeverChangesOldEvidence()
    {
        var source = ToServer(await SpawnTarget("Wrench"));
        var spooferNet = await PlaceInHands("ArcaneForensicSpoofer");
        var spoofer = ToServer(spooferNet);
        var copied = HandFingerprint.Mask(HandFingerprint.OrganicCode("training-A", "left"), 2);
        var original = HandFingerprint.OrganicCode("training-B", "right");
        var report = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<ForensicsComponent>(source).Fingerprints.Add(copied);
            report = SEntMan.SpawnAtPosition("ForensicReportPaper", SEntMan.GetCoordinates(PlayerCoords));
            SEntMan.System<PaperSystem>().SetContent(report, "Earlier result");
        });
        await Interact();
        await Server.WaitAssertion(() =>
        {
            var labels = SEntMan.System<SharedVerbSystem>().GetLocalVerbs(spoofer, SPlayer, typeof(AlternativeVerb))
                .Select(verb => verb.Text).ToArray();
            Assert.That(labels, Has.Some.EqualTo(Server.ResolveDependency<ILocalizationManager>()
                .GetString("arcane-forensic-spoof-print", ("slot", 1))));
            Assert.That(labels, Has.None.Contains(copied));
        });
        await UseInHand();
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(TryFindWindow<ArcaneForensicSpooferWindow>(out _), Is.True));

        const ForensicSpooferUiKey key = ForensicSpooferUiKey.Key;
        await SendBui(key, new ForensicSpooferCommand(ForensicSpooferAction.Rename, 1, "Captain"), spooferNet);
        await SendBui(key, new ForensicSpooferCommand(ForensicSpooferAction.Rename, 1, new string('x', 33)), spooferNet);
        await SendBui(key, new ForensicSpooferCommand(ForensicSpooferAction.Select, int.MaxValue), spooferNet);
        await SendBui(key, new ForensicSpooferCommand(ForensicSpooferAction.Apply), spooferNet);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SUiSys.TryGetUiState<ForensicSpooferState>(spoofer, key, out var state), Is.True);
            Assert.That(state!.Applying, Is.True);
            Assert.That(state.Selected, Is.EqualTo(1));
            Assert.That(state.Slots, Is.EqualTo(new[] { new ForensicSpooferSlot(1, false, "Captain") }));
        });

        var other = ToServer(await SpawnTarget("Crowbar"));
        await Server.WaitPost(() => SEntMan.EnsureComponent<ForensicsComponent>(other).Fingerprints.Add(original));
        await RunTicks(150);
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ForensicsComponent>(other).Fingerprints, Is.SupersetOf(new[] { original, copied }));
            Assert.That(SEntMan.GetComponent<ForensicsComponent>(source).Fingerprints, Does.Contain(copied));
            Assert.That(SEntMan.GetComponent<PaperComponent>(report).Content, Is.EqualTo("Earlier result"));
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(spoofer));
        });

        var bag = ToServer(await SpawnTarget("ArcaneEvidenceBag"));
        await RunTicks(150);
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(!SEntMan.TryGetComponent<ForensicsComponent>(bag, out var bagTraces) ||
                        !bagTraces.Fingerprints.Contains(copied), Is.True);
        });
    }

    [TestCase("ArcaneEvidenceBag")]
    [TestCase("ArcaneFingerprintLift")]
    [TestCase("MobHuman")]
    public async Task DeviceCannotReadOrPlantOnSealsCollectorsOrCharacters(string prototype)
    {
        var target = ToServer(await SpawnTarget(prototype));
        var spoofer = ToServer(await PlaceInHands("ArcaneForensicSpoofer"));
        var existing = HandFingerprint.OrganicCode("protected-evidence", "left");
        var plant = HandFingerprint.OrganicCode("different-trace", "right");

        await Server.WaitPost(() => SEntMan.EnsureComponent<ForensicsComponent>(target).Fingerprints.Add(existing));
        await Interact();
        await Server.WaitAssertion(() =>
        {
            var device = SEntMan.GetComponent<ArcaneForensicSpooferComponent>(spoofer);
            Assert.That(device.Samples, Is.Empty);
            var trace = new ImitationTrace(plant, false);
            device.Samples.Add(trace);
            device.Selected = trace;
            device.Applying = true;
        });
        await RunTicks(150);
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ForensicsComponent>(target).Fingerprints, Does.Contain(existing));
            Assert.That(SEntMan.GetComponent<ForensicsComponent>(target).Fingerprints, Does.Not.Contain(plant));
        });
    }
}
