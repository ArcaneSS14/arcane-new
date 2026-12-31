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
    // Arcane-Start
    private readonly ProtoId<OrganCategoryPrototype> _wings = "Wings";
    private readonly ProtoId<OrganCategoryPrototype> _armLeft = "ArmLeft";
    private readonly ProtoId<MarkingsGroupPrototype> _selectionGroup = "TestArcaneMarkingLimits";
    private readonly ProtoId<MarkingPrototype> _wingReplacement = "TestArcaneWingReplacement";
    private readonly ProtoId<MarkingPrototype> _leftArmFirst = "TestArcaneLeftArmFirst";
    private readonly ProtoId<MarkingPrototype> _leftArmSecond = "TestArcaneLeftArmSecond";
    private readonly ProtoId<MarkingPrototype> _leftArmThird = "TestArcaneLeftArmThird";
    private readonly ProtoId<MarkingPrototype> _deniedHead = "TestArcaneDeniedHead";

    [TestPrototypes]
    private const string SelectionPrototypes = """
- type: markingsGroup
  id: TestArcaneMarkingLimits
  onlyGroupWhitelisted: true
  limits:
    enum.HumanoidVisualLayers.Wings:
      limit: 1
      required: true
      default: [TestArcaneWingDefault]
    enum.HumanoidVisualLayers.LArm:
      limit: 2
      required: false
    enum.HumanoidVisualLayers.HeadTop:
      limit: 1
      required: false

- type: markingsGroup
  id: TestArcaneOtherMarkingGroup

- type: marking
  id: TestArcaneWingDefault
  bodyPart: Wings
  groupWhitelist: [TestArcaneMarkingLimits]
  sprites:
  - sprite: Mobs/Customization/Moth/moth_parts.rsi
    state: charred_l_arm

- type: marking
  id: TestArcaneWingReplacement
  bodyPart: Wings
  groupWhitelist: [TestArcaneMarkingLimits]
  sprites:
  - sprite: Mobs/Customization/Moth/moth_parts.rsi
    state: charred_l_arm

- type: marking
  id: TestArcaneLeftArmFirst
  bodyPart: LArm
  groupWhitelist: [TestArcaneMarkingLimits]
  sprites:
  - sprite: Mobs/Customization/Moth/moth_parts.rsi
    state: charred_l_arm

- type: marking
  id: TestArcaneLeftArmSecond
  bodyPart: LArm
  groupWhitelist: [TestArcaneMarkingLimits]
  sprites:
  - sprite: Mobs/Customization/Moth/moth_parts.rsi
    state: charred_l_arm

- type: marking
  id: TestArcaneLeftArmThird
  bodyPart: LArm
  groupWhitelist: [TestArcaneMarkingLimits]
  sprites:
  - sprite: Mobs/Customization/Moth/moth_parts.rsi
    state: charred_l_arm

- type: marking
  id: TestArcaneAllowedHead
  bodyPart: HeadTop
  groupWhitelist: [TestArcaneMarkingLimits]
  sprites:
  - sprite: Mobs/Customization/Moth/moth_parts.rsi
    state: charred_l_arm

- type: marking
  id: TestArcaneDeniedHead
  bodyPart: HeadTop
  groupWhitelist: [TestArcaneOtherMarkingGroup]
  sprites:
  - sprite: Mobs/Customization/Moth/moth_parts.rsi
    state: charred_l_arm
""";
    // Arcane-End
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
        // Arcane-Edit-Start
        SetSelectionFixture();
        Assert.That(Model.TrySelectMarking(_wings, HumanoidVisualLayers.Wings, _wingReplacement), Is.True,
            "You should be able to select a marking in a limit-1 category if another marking is selected");
        Assert.That(Model.SelectedMarkings(_wings, HumanoidVisualLayers.Wings)!, Has.Count.EqualTo(1));
        Assert.That(Model.SelectedMarkings(_wings, HumanoidVisualLayers.Wings)![0].MarkingId, Is.EqualTo(_wingReplacement));

        Assert.That(Model.TrySelectMarking(_armLeft, HumanoidVisualLayers.LArm, _leftArmFirst), Is.True);
        Assert.That(Model.SelectedMarkings(_armLeft, HumanoidVisualLayers.LArm)!, Has.Count.EqualTo(1));
        Assert.That(Model.SelectedMarkings(_armLeft, HumanoidVisualLayers.LArm)![0].MarkingId, Is.EqualTo(_leftArmFirst));

        Assert.That(Model.TrySelectMarking(_armLeft, HumanoidVisualLayers.LArm, _leftArmSecond), Is.True);
        Assert.That(Model.SelectedMarkings(_armLeft, HumanoidVisualLayers.LArm)!, Has.Count.EqualTo(2));
        Assert.That(Model.SelectedMarkings(_armLeft, HumanoidVisualLayers.LArm)![1].MarkingId, Is.EqualTo(_leftArmSecond));

        Assert.That(Model.TrySelectMarking(_armLeft, HumanoidVisualLayers.LArm, _leftArmThird), Is.False);
        Assert.That(Model.TrySelectMarking(Head, HumanoidVisualLayers.HeadTop, _deniedHead), Is.False);

        Model.EnforceLimits = false;
        Assert.That(Model.TrySelectMarking(_armLeft, HumanoidVisualLayers.LArm, _leftArmThird), Is.True);
        Assert.That(Model.SelectedMarkings(_armLeft, HumanoidVisualLayers.LArm)!, Has.Count.EqualTo(3));
        Assert.That(Model.SelectedMarkings(_armLeft, HumanoidVisualLayers.LArm)![2].MarkingId, Is.EqualTo(_leftArmThird));
        // Arcane-Edit-End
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
    private void SetSelectionFixture()
    {
        Model = new MarkingsViewModel
        {
            OrganData = new()
            {
                [_wings] = new OrganMarkingData { Group = _selectionGroup, Layers = [HumanoidVisualLayers.Wings] },
                [_armLeft] = new OrganMarkingData { Group = _selectionGroup, Layers = [HumanoidVisualLayers.LArm] },
                [Head] = new OrganMarkingData { Group = _selectionGroup, Layers = [HumanoidVisualLayers.HeadTop] },
            },
            OrganProfileData = new()
            {
                [_wings] = new OrganProfileData { Sex = Sex.Male },
                [_armLeft] = new OrganProfileData { Sex = Sex.Male },
                [Head] = new OrganProfileData { Sex = Sex.Male },
            },
        };
        Model.ValidateMarkings();
    }

    [MarkingTest]
    [TestCase("TestArcaneAllowedHead", true)]
    [TestCase("TestArcaneDeniedHead", false)]
    public void MarkingGroupRestrictionsArePreservedAfterValidation(string marking, bool allowed)
    {
        SetSelectionFixture();
        var markingId = new ProtoId<MarkingPrototype>(marking);
        const HumanoidVisualLayers layer = HumanoidVisualLayers.HeadTop;
        Assert.That(Manager.MarkingsByLayer(layer).ContainsKey(marking), Is.True,
            "The menu must list the marking in its intended layer.");
        Assert.That(Model.TrySelectMarking(Head, layer, markingId), Is.EqualTo(allowed));
        Model.ValidateMarkings();
        Assert.That(Model.IsMarkingSelected(Head, layer, markingId), Is.EqualTo(allowed));
    }
    // Arcane-End
}
