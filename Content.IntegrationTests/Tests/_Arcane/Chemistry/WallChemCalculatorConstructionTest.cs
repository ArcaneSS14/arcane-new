using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Richtext;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Arcane.Chemistry;
using Content.Shared.Emag.Systems;
using Content.Shared.Guidebook;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Research.Prototypes;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Chemistry;

public sealed class WallChemCalculatorConstructionTest : InteractionTest
{
    private const string Planner = "WallChemCalculator";
    private const string Frame = "WallChemCalculatorFrame";
    private const string Board = "WallChemCalculatorCircuitboard";

    [Test]
    public async Task InstallAndRecoverOriginalBoard()
    {
        await BuildWallFrame(verifyWallRequired: true);

        await InteractUsing("APCElectronics");
        AssertPrototype(Frame);

        var board = SEntMan.GetEntity(await PlaceInHands(Board));
        await Interact();
        AssertPrototype(Planner);
        await Server.WaitAssertion(() =>
        {
            var container = SEntMan.GetComponent<ContainerManagerComponent>(SEntMan.GetEntity(Target!.Value));
            Assert.That(container.Containers["board"].ContainedEntities, Is.EqualTo(new[] { board }));
        });

        await InteractUsing(Pry);
        AssertPrototype(Frame);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(board));
            Assert.That(SEntMan.GetComponent<ContainerManagerComponent>(SEntMan.GetEntity(Target!.Value))
                .Containers["board"].ContainedEntities, Is.Empty);
        });
        await InteractUsing(Screw);
        AssertDeleted();
        await FindEntity((Steel, 3));
    }

    private async Task BuildWallFrame(bool verifyWallRequired = false)
    {
        TargetCoords = SEntMan.GetNetCoordinates(SEntMan.GetCoordinates(PlayerCoords).Offset(Vector2.UnitY));
        await SetTile(Plating, grid: MapData.Grid);
        if (verifyWallRequired)
            await StartConstruction(Planner, shouldSucceed: false);
        await Spawn("WallSolid");
        await StartConstruction(Planner);
        await InteractUsing(Steel, 3);
        await RunTicks(8);
        Assert.That(Target?.IsClientSide(), Is.False, "The server did not create the wall frame.");
        AssertPrototype(Frame);
    }

    [Test]
    public async Task OnlySequencerUnlocksIndividualPlanner()
    {
        await BuildWallFrame();
        await InteractUsing(Board);
        AssertPrototype(Planner);
        var second = SEntMan.GetEntity(await Spawn(Planner, PlayerCoords));
        var target = SEntMan.GetEntity(Target!.Value);
        var emag = SEntMan.System<EmagSystem>();
        var ui = SEntMan.System<SharedUserInterfaceSystem>();

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<TransformComponent>(target).Anchored, Is.True));
        await Activate();
        await Server.WaitAssertion(() =>
            Assert.That(ui.IsUiOpen(target, ChemCalculatorUiKey.Key, SPlayer), Is.False));

        var power = SEntMan.System<SharedPowerReceiverSystem>();
        await Server.WaitPost(() => power.SetNeedsPower(target, false));
        await RunTicks(15);
        await Activate();
        await Server.WaitAssertion(() =>
        {
            Assert.That(power.IsPowered(target), Is.True, "The fixture must supply power.");
            Assert.That(ui.IsUiOpen(target, ChemCalculatorUiKey.Key, SPlayer), Is.True);
            Assert.That(ui.TryGetUiState<ChemCalculatorUiState>(target, ChemCalculatorUiKey.Key, out var state), Is.True);
            Assert.That(state, Is.Not.Null);
            var catalog = state!;
            Assert.That(catalog.ShowRestricted, Is.False);
            Assert.That(catalog.AllowedReactions.Select(id => id.Id), Does.Contain("Bicaridine").And.Contain("Pax"));
            Assert.That(catalog.AllowedReactions.Select(id => id.Id), Does.Not.Contain("Nocturine").And.Not.Contain("Mojito"));
            Assert.That(catalog.AllowedReagents.Select(id => id.Id), Does.Contain("Bicaridine").And.Contain("Pax").And.Contain("Iron"));
            Assert.That(catalog.AllowedReagents.Select(id => id.Id), Does.Not.Contain("BlindToxin").And.Not.Contain("Mojito").And.Not.Contain("Echion"));
            Assert.That(catalog.AllowedReactions.Select(id => id.Id), Does.Contain("BloodBreakdown").And.Contain("CarbonDioxideBreakdown"));
        });

        await InteractUsing("AccessBreaker");
        await Server.WaitAssertion(() =>
            Assert.That(emag.CheckFlag(target, EmagType.Interaction), Is.False));

        await InteractUsing("Emag");
        await Server.WaitAssertion(() =>
        {
            Assert.That(emag.CheckFlag(target, EmagType.Interaction), Is.True);
            Assert.That(emag.CheckFlag(second, EmagType.Interaction), Is.False);
            Assert.That(ui.TryGetUiState<ChemCalculatorUiState>(target, ChemCalculatorUiKey.Key, out var state), Is.True);
            Assert.That(state, Is.Not.Null);
            var catalog = state!;
            Assert.That(catalog.ShowRestricted, Is.True);
            Assert.That(catalog.AllowedReactions.Select(id => id.Id), Does.Contain("Nocturine").And.Contain("Faoli"));
            Assert.That(catalog.AllowedReactions.Select(id => id.Id), Does.Not.Contain("Mojito"));
            Assert.That(catalog.AllowedReagents.Select(id => id.Id), Does.Contain("BlindToxin").And.Contain("Echion").And.Not.Contain("Mojito"));
        });

        await InteractUsing(Pry);
        AssertPrototype(Frame);
        await InteractUsing(Board);
        AssertPrototype(Planner);
        var rebuilt = SEntMan.GetEntity(Target!.Value);
        await Server.WaitAssertion(() =>
            Assert.That(emag.CheckFlag(rebuilt, EmagType.Interaction), Is.False));
    }

    [TestCase("en-US", "NanoChem Chemical Terminal", "Restricted reaction index")]
    [TestCase("ru-RU", "Химический терминал NanoChem", "Нелицензированная картотека")]
    public async Task GuidePagesRender(string culture, string standardTitle, string restrictedTitle)
    {
        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var parser = Client.ResolveDependency<DocumentParsingManager>();
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var resources = Client.ResolveDependency<IResourceManager>();
            var previous = loc.DefaultCulture!;
            try
            {
                loc.SetCulture(CultureInfo.GetCultureInfo(culture));
                var chemist = prototypes.Index(new ProtoId<GuideEntryPrototype>("Chemist"));
                Assert.That(chemist.Children.Select(entry => entry.Id), Does.Contain("ArcaneSynthesisPlanner"));
                foreach (var (id, title) in new[]
                         {
                             ("ArcaneSynthesisPlanner", standardTitle),
                             ("ArcaneSynthesisPlannerRestricted", restrictedTitle),
                         })
                {
                    var entry = prototypes.Index<GuideEntryPrototype>(id);
                    var path = parser.ResolveDocumentPath(entry.Text);
                    var text = resources.ContentFileReadAllText(path);
                    Assert.That(text, Does.Contain(title));
                    Assert.That(parser.TryAddMarkup(new Document(), text), Is.True);
                }
            }
            finally
            {
                loc.SetCulture(previous);
            }
        });
    }

    [Test]
    public async Task CatalogUsesReagentGroupsAndExcludesDrinksInBothModes()
    {
        await Server.WaitAssertion(() =>
        {
            var id = new ProtoId<ChemCalculatorCatalogPrototype>("ArcaneStationChemistry");
            var catalog = ProtoMan.Index(id);
            var recipe = new ProtoId<LatheRecipePrototype>(Board);
            Assert.That(ProtoMan.Index(new ProtoId<LatheRecipePackPrototype>("MedicalBoardsStatic")).Recipes,
                Does.Contain(recipe));
            Assert.That(ProtoMan.Index(new ProtoId<TechnologyPrototype>("ChemSynthesis")).RecipeUnlocks,
                Does.Contain(recipe));
            var standard = catalog.GetRecipes(ProtoMan, false).Select(recipe => recipe.ID).ToHashSet();
            var unlocked = catalog.GetRecipes(ProtoMan, true).Select(recipe => recipe.ID).ToHashSet();
            Assert.That(standard, Does.Contain("Bicaridine").And.Contain("Pax"));
            Assert.That(standard, Does.Not.Contain("Nocturine").And.Not.Contain("Faoli"));
            Assert.That(unlocked, Does.Contain("Nocturine").And.Contain("Faoli").And.Contain("Pax"));
            Assert.That(standard, Does.Not.Contain("Mojito"));
            Assert.That(unlocked, Does.Not.Contain("Mojito").And.Not.Contain("SyndicateBomb"));
        });
    }
}
