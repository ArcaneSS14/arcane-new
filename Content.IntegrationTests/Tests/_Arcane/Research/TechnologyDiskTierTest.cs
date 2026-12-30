#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Research.Prototypes;
using Content.Shared.Research.TechnologyDisk.Components;
using Robust.Shared.Prototypes;
using Content.Shared.Research.TechnologyDisk.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane.Research;

[TestOf(typeof(TechnologyDiskSystem))]
public sealed class TechnologyDiskTierTest : GameTest
{
    private const string Disk = "TestTechnologyDiskRolledTierThree";

    [TestPrototypes]
    private const string Prototypes = @"
- type: weightedRandom
  id: TestTechDiskOnlyTierThree
  weights:
    3: 1

- type: techDiscipline
  id: ArcaneTestSparseDiskDiscipline
  name: research-discipline-scientific
  uiName: Test
  color: '#793482'
  icon:
    sprite: Objects/Tools/seclite.rsi
    state: seclite
  tierPrerequisites:
    1: 0
    2: 0
    3: 0

- type: technology
  id: ArcaneTestSparseDiskTechnology
  name: research-technology-basic-arms-name
  icon:
    sprite: Objects/Tools/seclite.rsi
    state: seclite
  discipline: ArcaneTestSparseDiskDiscipline
  tier: 2
  pointCosts:
  - type: General
    amount: 100
  recipeUnlocks:
  - ForensicPad
  position: 0,0

- type: entity
  parent: TechnologyDisk
  id: TestTechnologyDiskRolledTierThree
  components:
  - type: TechnologyDisk
    discipline: ArcaneTestSparseDiskDiscipline
    tierWeightPrototype: TestTechDiskOnlyTierThree
";

    [Test]
    public async Task RolledTierWithoutRecipesFallsBack()
    {
        await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var disk = SSpawnAtPosition(Disk, TestMap!.GridCoords);
            var component = SComp<TechnologyDiskComponent>(disk);
            Assert.That(component.Tier, Is.EqualTo(2));
            Assert.That(component.Recipes, Is.EqualTo(new[] { new ProtoId<LatheRecipePrototype>("ForensicPad") }));
        });
    }
}
