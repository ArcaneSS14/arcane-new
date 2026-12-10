using Content.Client._Arcane.Emotes;
using NUnit.Framework;

namespace Content.Tests.Client._Arcane.Emotes;

[TestFixture]
public sealed class RpBinderVisibilityTest
{
    [Test]
    public void ChangesToKnownDepartmentsPreserveOtherServers()
    {
        var visible = RpBinderController.MergeVisibility(["", "Service"], ["", "Medical", "Service"],
            ["Medical", "OtherServer"]);
        Assert.That(visible, Is.EqualTo(new[] { "", "OtherServer", "Service" }));
    }

    [Test]
    public void DefaultsClearTheOverrideRatherThanSavingCurrentDepartments()
    {
        var visible = RpBinderController.MergeVisibility(null, ["", "Medical"], ["Medical", "OtherServer"]);
        Assert.That(visible, Is.Null);
    }
}
