using Content.Client.Humanoid;
using Content.IntegrationTests.Pair;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests.Markings;

[AttributeUsage(AttributeTargets.Method)]
public sealed class MarkingTestAttribute : TestAttribute, IWrapTestMethod
{
    private sealed class MarkingTestCommand(TestCommand inner) : DelegatingTestCommand(inner)
    {
        public override TestResult Execute(TestExecutionContext context)
        {
            var fixture = innerCommand.Test.Fixture as MarkingsViewModelTests;
            fixture!.Client.WaitAssertion(() =>
                {
                    context.CurrentResult = innerCommand.Execute(context);
                })
                .Wait();
            return context.CurrentResult;
        }
    }

    public TestCommand Wrap(TestCommand command)
    {
        return new MarkingTestCommand(command);
    }
}

[TestFixture]
[TestOf(typeof(MarkingsViewModel))]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class MarkingsViewModelTests
{
    public ProtoId<SpeciesPrototype> TestSpecies = "Moth";
    public ProtoId<OrganCategoryPrototype> Head = "Head";
    public ProtoId<OrganCategoryPrototype> Torso = "Torso";
    public ProtoId<MarkingPrototype> MothAntennasCharred = "MothAntennasCharred";
    public ProtoId<MarkingPrototype> MothChestCharred = "MothChestCharred";
    public ProtoId<MarkingPrototype> MothChestDeathhead = "MothChestDeathhead";
    public ProtoId<MarkingPrototype> MothChestFan = "MothChestFan";
    public ProtoId<MarkingPrototype> LizardHornsCurled = "LizardHornsCurled";
    public ProtoId<MarkingPrototype> MothAntennasDefault = "MothAntennasDefault";

    public TestPair Pair = default!;
    public RobustIntegrationTest.ClientIntegrationInstance Client => Pair.Client;
    public MarkingsViewModel Model = default!;
    public MarkingManager Manager = default!;

    [SetUp]
    public async Task SetUp()
    {
        Pair = await PoolManager.GetServerClient(testContext: new NUnitTestContextWrap(TestContext.CurrentContext, TestContext.Out));
        await Client.WaitPost(() =>
        {
            Model = new MarkingsViewModel();
            Manager = Client.ResolveDependency<MarkingManager>();

            Model.OrganData = Manager.GetMarkingData(TestSpecies);
            Model.OrganProfileData = Manager.GetProfileData(TestSpecies, Sex.Male, Color.White, Color.White);
            Model.ValidateMarkings();
        });
    }

    [TearDown]
    public async Task TearDown()
    {
        await Pair.CleanReturnAsync();
    }

    [MarkingTest]
    public void MarkingSelection()
    {
        Assert.That(Model.TrySelectMarking(Head, HumanoidVisualLayers.HeadTop, MothAntennasCharred), Is.True, "You should be able to select a marking in a limit-1 category if another marking is selected");
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)!, Has.Count.EqualTo(1), "The markings model should respect the limits when selecting markings");
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)![0].MarkingId, Is.EqualTo(MothAntennasCharred), "The markings model should have replaced the default marking with charred antennae");

        Assert.That(Model.TrySelectMarking(Torso, HumanoidVisualLayers.Chest, MothChestCharred), Is.True);
        Assert.That(Model.SelectedMarkings(Torso, HumanoidVisualLayers.Chest)!, Has.Count.EqualTo(1));
        Assert.That(Model.SelectedMarkings(Torso, HumanoidVisualLayers.Chest)![0].MarkingId, Is.EqualTo(MothChestCharred));

        Assert.That(Model.TrySelectMarking(Torso, HumanoidVisualLayers.Chest, MothChestDeathhead), Is.True);
        Assert.That(Model.SelectedMarkings(Torso, HumanoidVisualLayers.Chest)!, Has.Count.EqualTo(2));
        Assert.That(Model.SelectedMarkings(Torso, HumanoidVisualLayers.Chest)![1].MarkingId, Is.EqualTo(MothChestDeathhead));

        Assert.That(Model.TrySelectMarking(Torso, HumanoidVisualLayers.Chest, MothChestFan), Is.False);
        Assert.That(Model.TrySelectMarking(Head, HumanoidVisualLayers.HeadTop, LizardHornsCurled), Is.False);

        Model.EnforceLimits = false;
        Assert.That(Model.TrySelectMarking(Torso, HumanoidVisualLayers.Chest, MothChestFan), Is.True);
        Assert.That(Model.SelectedMarkings(Torso, HumanoidVisualLayers.Chest)!, Has.Count.EqualTo(3));
        Assert.That(Model.SelectedMarkings(Torso, HumanoidVisualLayers.Chest)![2].MarkingId, Is.EqualTo(MothChestFan));
    }

    [MarkingTest]
    public void MarkingDeselection()
    {
        Assert.That(Model.TryDeselectMarking(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault), Is.False);
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)!, Has.Count.EqualTo(1));
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)![0].MarkingId, Is.EqualTo(MothAntennasDefault));

        Model.EnforceLimits = false;

        Assert.That(Model.TryDeselectMarking(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault), Is.True);
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)!, Has.Count.EqualTo(0));
    }

    [MarkingTest]
    public void MarkingColors()
    {
        Model.TrySetMarkingColor(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault, 0, Color.AliceBlue);
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)![0].MarkingColors[0], Is.EqualTo(Color.AliceBlue));
    }

    [MarkingTest]
    public void MarkingColorRestoration()
    {
        Model.EnforceLimits = false;
        Model.TrySetMarkingColor(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault, 0, Color.AliceBlue);
        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)![0].MarkingColors[0], Is.EqualTo(Color.AliceBlue));

        Assert.That(Model.TryDeselectMarking(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault), Is.True);
        Assert.That(Model.TrySelectMarking(Head, HumanoidVisualLayers.HeadTop, MothAntennasDefault), Is.True);

        Assert.That(Model.SelectedMarkings(Head, HumanoidVisualLayers.HeadTop)![0].MarkingColors[0], Is.EqualTo(Color.AliceBlue));
    }

    // Arcane-Start
    [MarkingTest]
    [TestCase("MobIPCHeadDefault")]
    [TestCase("AndroidHeadMaleSynt")]
    [TestCase("AndroidHeadFemaleSynt")]
    public void IpcHairRemainsOptionalAndSurvivesAppearanceReload(string headMarking)
    {
        ProtoId<SpeciesPrototype> species = "IPC";
        const Sex sex = Sex.Unsexed;
        const HumanoidVisualLayers hair = HumanoidVisualLayers.Hair;
        ProtoId<MarkingPrototype> firstHair = "HumanHairAfro";
        ProtoId<MarkingPrototype> secondHair = "HumanHairBedhead";
        var defaultAppearance = HumanoidCharacterAppearance.DefaultWithSpecies(species, sex);

        MarkingsViewModel LoadAppearance(HumanoidCharacterAppearance appearance) => new()
        {
            OrganData = Manager.GetMarkingData(species),
            OrganProfileData = Manager.GetProfileData(species, sex, appearance.SkinColor, appearance.EyeColor),
            Markings = appearance.Markings,
        };

        Assert.That(defaultAppearance.Markings[Head].ContainsKey(hair), Is.False);
        var editor = LoadAppearance(defaultAppearance);
        Assert.That(editor.OrganData[Head].Layers, Does.Contain(hair));
        Assert.That(editor.TrySelectMarking(Head, HumanoidVisualLayers.Head, new ProtoId<MarkingPrototype>(headMarking)), Is.True);
        Assert.That(editor.TrySelectMarking(Head, hair, firstHair), Is.True);
        Assert.That(editor.TrySelectMarking(Head, hair, secondHair), Is.True);
        editor.TrySetMarkingColor(Head, hair, secondHair, 0, Color.AliceBlue);

        var savedAppearance = HumanoidCharacterAppearance.EnsureValid(defaultAppearance.WithMarkings(editor.Markings), species, sex);
        var reopenedEditor = LoadAppearance(savedAppearance);
        Assert.That(reopenedEditor.IsMarkingSelected(Head, HumanoidVisualLayers.Head, new ProtoId<MarkingPrototype>(headMarking)), Is.True);
        var reopenedHair = reopenedEditor.SelectedMarkings(Head, hair)!;
        Assert.That(reopenedHair, Has.Count.EqualTo(1));
        Assert.That(reopenedHair[0].MarkingId, Is.EqualTo(secondHair));
        Assert.That(reopenedHair[0].MarkingColors[0], Is.EqualTo(Color.AliceBlue));
        Assert.That(reopenedEditor.TryDeselectMarking(Head, hair, secondHair), Is.True);
        Assert.That(reopenedEditor.SelectedMarkings(Head, hair), Is.Empty);
    }
    // Arcane-End

    // Arcane-Start
    [MarkingTest]
    [TestCase("Human", "Head", HumanoidVisualLayers.HeadTop, "CatEars", true)]
    [TestCase("Dwarf", "Head", HumanoidVisualLayers.HeadTop, "CatEars", true)]
    [TestCase("Demon", "Head", HumanoidVisualLayers.HeadTop, "CatEars", true)]
    [TestCase("IPC", "Head", HumanoidVisualLayers.HeadTop, "CatEars", true)]
    [TestCase("Rodentia", "Head", HumanoidVisualLayers.HeadTop, "RodentiaHeadTopMouseEars2", true)]
    [TestCase("Rodentia", "Tail", HumanoidVisualLayers.Tail, "RodentiaTailMouse2", true)]
    [TestCase("Demon", "Head", HumanoidVisualLayers.HeadSide, "PiercingRightEar", true)]
    [TestCase("Demon", "Head", HumanoidVisualLayers.HeadSide, "PiercingLeftEar", true)]
    [TestCase("Demon", "Head", HumanoidVisualLayers.Head, "PiercingNose", true)]
    [TestCase("Demon", "Torso", HumanoidVisualLayers.Chest, "PiercingPubis", true)]
    [TestCase("Demon", "Torso", HumanoidVisualLayers.Chest, "PiercingNipples", true)]
    [TestCase("Demon", "Torso", HumanoidVisualLayers.Chest, "PiercingBellybutton", true)]
    [TestCase("Demon", "Eyes", HumanoidVisualLayers.Eyes, "TattooEyeRight", true)]
    [TestCase("Demon", "Eyes", HumanoidVisualLayers.Eyes, "TattooEyeLeft", true)]
    [TestCase("Human", "Eyes", HumanoidVisualLayers.Eyes, "TattooEyeRight", true)]
    [TestCase("Human", "Eyes", HumanoidVisualLayers.Eyes, "TattooEyeLeft", true)]
    [TestCase("Human", "Head", HumanoidVisualLayers.HeadSide, "PiercingRightEar", true)]
    [TestCase("Human", "Head", HumanoidVisualLayers.HeadTop, "RodentiaHeadTopMouseEars2", false)]
    [TestCase("Human", "Tail", HumanoidVisualLayers.Tail, "RodentiaTailMouse2", false)]
    public void ArcaneMarkingsRemainSelectableAfterValidation(string species, string organ,
        HumanoidVisualLayers layer, string marking, bool allowed)
    {
        var speciesId = new ProtoId<SpeciesPrototype>(species);
        var organId = new ProtoId<OrganCategoryPrototype>(organ);
        var markingId = new ProtoId<MarkingPrototype>(marking);
        Assert.That(Manager.MarkingsByLayer(layer).ContainsKey(marking), Is.True, "The menu must list the marking in its intended layer.");
        Model = new MarkingsViewModel
        {
            OrganData = Manager.GetMarkingData(speciesId),
            OrganProfileData = Manager.GetProfileData(speciesId, Sex.Male, Color.White, Color.White),
        };
        Model.ValidateMarkings();
        Assert.That(Model.TrySelectMarking(organId, layer, markingId), Is.EqualTo(allowed));
        Model.ValidateMarkings();
        Assert.That(Model.IsMarkingSelected(organId, layer, markingId), Is.EqualTo(allowed));
    }
    // Arcane-End
}
