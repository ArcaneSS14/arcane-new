using Content.Arcane.Client.Chemistry;
using NUnit.Framework;

namespace Content.Tests.Client._Arcane.Chemistry;

[TestFixture]
public sealed class NanoChemVesselComparisonTest
{
    [Test]
    public void CompleteOrderFromStockIsNotAnUnavailablePlan()
    {
        Assert.That(NanoChemWindow.ImprovesVesselPlan((0, 0), (0, 0)), Is.False);
        Assert.That(NanoChemWindow.ImprovesVesselPlan((0, 0), (1, 1)), Is.False);
        Assert.That(NanoChemWindow.ImprovesVesselPlan(null, (0, 0)), Is.True);
    }

    [Test]
    public void PreferFewerActionsBeforeNumberOfBatches()
    {
        Assert.That(NanoChemWindow.ImprovesVesselPlan((4, 1), (3, 2)), Is.True);
        Assert.That(NanoChemWindow.ImprovesVesselPlan((4, 2), (4, 1)), Is.True);
        Assert.That(NanoChemWindow.ImprovesVesselPlan((4, 2), (5, 1)), Is.False);
    }
}
