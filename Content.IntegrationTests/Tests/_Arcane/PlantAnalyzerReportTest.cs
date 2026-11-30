using System.Linq;
using Content.Arcane.Client.Botany;
using Content.Arcane.Shared.Botany;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Botany.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Trauma.Client.Botany.PlantAnalyzer.UI;
using Content.Trauma.Shared.Botany.PlantAnalyzer;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class PlantAnalyzerReportTest : InteractionTest
{
    public override async Task DoTeardown()
    {
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.Message);
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.StackTrace);
        await base.DoTeardown();
    }

    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task EmptyAndOccupiedTrayUpdateThroughRealScanAndUi()
    {
        var trayNet = await SpawnTarget("hydroponicsTray");
        var tray = SEntMan.GetEntity(trayNet);
        var analyzerNet = await PlaceInHands("PlantAnalyzerDebug");
        var analyzer = SEntMan.GetEntity(analyzerNet);
        await Server.WaitAssertion(() =>
        {
            var solutions = Server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(tray, "soil", out var solution), Is.True);
            Assert.That(solutions.TryAddReagent(solution!.Value, "RobustHarvest", FixedPoint2.New(2)), Is.True);
        });
        await Interact();
        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            var state = Report(analyzer);
            Assert.That(state.Plant, Is.Null);
            Assert.That(state.Tray, Is.Not.Null);
            Assert.That(state.Tray!.Reagents.Single(r => r.Reagent == "RobustHarvest").Quantity,
                Is.EqualTo(FixedPoint2.New(2)));
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(CUiSys.TryGetOpenUi<PlantAnalyzerBUI>(CEntMan.GetEntity(analyzerNet),
                PlantAnalyzerUiKey.Key, out _), Is.True);
            Assert.That(TryFindWindow<PlantAnalyzerWindow>(out var window), Is.True);
            Assert.That(window!.FindControl<Label>("NoData").Visible, Is.False);
            var report = window.FindControl<BoxContainer>("ScanSummary").Children.OfType<PlantAnalyzerReportControl>().Single();
            Assert.That(report.FindControl<BoxContainer>("TrayStatus").Visible, Is.True);
            Assert.That(report.FindControl<BoxContainer>("PlantStatus").Visible, Is.False);
            Assert.That(report.FindControl<BoxContainer>("Reagents").ChildCount, Is.GreaterThan(0));
        });

        EntityUid plant = default;
        await Server.WaitAssertion(() =>
        {
            var trays = Server.System<PlantTraySystem>();
            trays.AdjustWater((tray, null), -25f);
            plant = SEntMan.SpawnAtPosition("WheatPlants", SEntMan.GetCoordinates(TargetCoords));
            trays.PlantingPlantInTray((tray, null), plant, healthOverride: 15f);
        });
        await Pair.RunTicksSync(75);
        await Server.WaitAssertion(() =>
        {
            var state = Report(analyzer);
            Assert.That(state.Plant, Is.Not.Null);
            Assert.That(state.Plant!.Health, Is.EqualTo(SComp<PlantHolderComponent>(plant).Health));
            Assert.That(state.Tray!.Water, Is.EqualTo(75f));
        });
        await Interact();
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PlantAnalyzerWindow>(out var window), Is.True);
            var report = window!.FindControl<BoxContainer>("ScanSummary").Children.OfType<PlantAnalyzerReportControl>().Single();
            Assert.That(report.FindControl<BoxContainer>("PlantStatus").Visible, Is.True);
            Assert.That(window.FindControl<Collapsible>("ScanGenes").Visible, Is.True);
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(plant));
        await Pair.RunTicksSync(75);
        await Server.WaitAssertion(() => Assert.That(Report(analyzer).Plant, Is.Null));

        await Server.WaitPost(() => SUiSys.CloseUi(analyzer, PlantAnalyzerUiKey.Key));
        await Pair.RunTicksSync(5);
        await Activate(analyzerNet);
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PlantAnalyzerWindow>(out var window), Is.True);
            Assert.That(window!.FindControl<BoxContainer>("ScanSummary").ChildCount, Is.EqualTo(1));
        });

        await Server.WaitPost(() => SEntMan.DeleteEntity(tray));
        await Pair.RunTicksSync(75);
        await Server.WaitAssertion(() => Assert.That(Report(analyzer).TargetName, Is.Null));
    }

    [Test]
    public async Task CancellationAndNativeGeneticModesRemainFunctional()
    {
        await SpawnTarget("hydroponicsTray");
        var analyzerNet = await PlaceInHands("PlantAnalyzer");
        var analyzer = SEntMan.GetEntity(analyzerNet);
        await Interact(awaitDoAfters: false);
        await Drop();
        await Pair.RunTicksSync(200);
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<PlantAnalyzerComponent>(analyzer).Scanned, Is.Null));
        await Pickup(analyzerNet);
        await Activate(analyzerNet);
        await Pair.RunTicksSync(10);

        foreach (var mode in new[] { PlantAnalyzerModes.DeleteMutations, PlantAnalyzerModes.Extract, PlantAnalyzerModes.Implant })
        {
            await SetMode(mode);
            await Interact();
            await Server.WaitAssertion(() =>
            {
                var comp = SEntMan.GetComponent<PlantAnalyzerComponent>(analyzer);
                Assert.That(comp.Busy, Is.False, "Gene modes must not start on an empty tray.");
                Assert.That(comp.Scanned, Is.Null);
            });
        }

        var seedNet = await SpawnTarget("WheatSeeds");
        var seed = SEntMan.GetEntity(seedNet);
        await SetMode(PlantAnalyzerModes.Scan);
        await Interact();
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<PlantAnalyzerComponent>(analyzer).Scanned, Is.EqualTo(seed)));

        await SetMode(PlantAnalyzerModes.Extract);
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(seed), Is.True);
            Assert.That(SEntMan.GetComponent<PlantAnalyzerComponent>(analyzer).GeneBank, Has.Count.EqualTo(1));
        });

        var recipientNet = await SpawnTarget("WheatSeeds");
        var recipient = SEntMan.GetEntity(recipientNet);
        await SetMode(PlantAnalyzerModes.Implant);
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SeedComponent>(recipient).PlantData, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<PlantAnalyzerComponent>(analyzer).GeneBank, Has.Count.EqualTo(1));
        });
        await SetMode(PlantAnalyzerModes.DeleteMutations);
        await Interact();
        await Server.WaitAssertion(() => Assert.That(SEntMan.Deleted(recipient), Is.False));
    }

    private PlantAnalyzerReportState Report(EntityUid analyzer)
    {
        Assert.That(SUiSys.TryGetUiState<PlantAnalyzerReportState>(analyzer, PlantAnalyzerUiKey.Key, out var state), Is.True);
        return state!;
    }

    private async Task SetMode(PlantAnalyzerModes mode)
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(TryFindWindow<PlantAnalyzerWindow>(out var window), Is.True);
            window!.FindControl<TabContainer>("Tabs").CurrentTab = (int) mode;
        });
        await Pair.RunTicksSync(10);
    }
}
