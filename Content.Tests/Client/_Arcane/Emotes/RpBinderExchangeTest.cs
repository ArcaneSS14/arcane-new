using System.Text;
using Content.Arcane.Client.Chat.RpBinder;
using NUnit.Framework;

namespace Content.Tests.Client._Arcane.Emotes;

[TestFixture]
public sealed class RpBinderExchangeTest
{
    [Test]
    public void ImportRejectsExcessiveDeclaredCounts()
        => Assert.That(RpBinderExchange.Parse(Encoding.UTF8.GetBytes("SS14-RPB\t1\nS\t0\t1\t999999\t1\n")), Is.Null);

    [Test]
    public void ExportRejectsIconsThatImportRejects()
    {
        var data = new RpBinderData();
        data.Current.Folders.Add(new RpFolder
        {
            Name = "Folder",
            Icon = new RpIcon { Kind = "texture", Value = "/Textures/../icon.png" },
        });

        Assert.That(RpBinderExchange.Serialize(data, out var error), Is.Null);
        Assert.That(error.Reason, Is.EqualTo(RpBinderExchange.ExportFailure.InvalidIcon));

        data.Current.Folders[0].Icon!.Value = "/Textures/Interface/icon.png";
        Assert.That(RpBinderExchange.Parse(RpBinderExchange.Serialize(data, out _)!), Is.Not.Null);
    }

    [Test]
    public void ExportIdentifiesLegacyScriptThatNeedsRepair()
    {
        var data = new RpBinderData { Profiles = [new RpProfile { Name = "Medical" }] };
        data.Current.Entries.Add(new RpEntry { Name = "Call", Script = ";Legacy radio message" });

        Assert.That(data.IsValid(retainLegacyScripts: true), Is.True);
        Assert.That(RpBinderExchange.Serialize(data, out var error), Is.Null);
        Assert.That(error, Is.EqualTo(new RpBinderExchange.ExportError(
            RpBinderExchange.ExportFailure.InvalidScript, "Medical", "Call")));
    }
}
