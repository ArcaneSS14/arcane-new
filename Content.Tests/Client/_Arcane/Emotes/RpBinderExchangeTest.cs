using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Content.Client._Arcane.Emotes;
using NUnit.Framework;
using Robust.Client.Input;

namespace Content.Tests.Client._Arcane.Emotes;

[TestFixture]
public sealed class RpBinderExchangeTest
{
    [Test]
    public async Task RoundTripPreservesFolderTreeUnicodeAndVisibleDepartments()
    {
        var original = Example();
        using var stream = new MemoryStream(RpBinderExchange.Serialize(original));
        var parsed = await RpBinderExchange.ReadStream(stream, CancellationToken.None);
        Assert.That(parsed, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(parsed!.RememberDepartments, Is.True);
            Assert.That(parsed.VisibleDepartments, Is.EqualTo(new[] { "", "Medical" }));
            Assert.That(parsed.Current.Folders[1].Name, Is.EqualTo("Осмотр"));
            Assert.That(parsed.Current.Folders[1].Parent, Is.Zero);
            Assert.That(parsed.Current.Folders[1].Icon!.State, Is.EqualTo("folder-white"));
            Assert.That(parsed.Current.Entries[0].Script, Is.EqualTo("*{кивает|машет рукой}. | 4\nЗдравствуйте!"));
            Assert.That(parsed.Current.Entries[0].Chord!.Key, Is.EqualTo(Keyboard.Key.F9));
        }
    }

    [Test]
    public void CyclesDepthAndOrphansAreRejectedBeforeDrawingOrPlayback()
    {
        var data = Example();
        data.Current.Folders[0].Parent = 1;
        Assert.That(data.IsValid(), Is.False);
        data.Current.Folders[0].Parent = 100;
        Assert.That(data.IsValid(), Is.False);
        data.Current.Folders[0].Parent = -1;
        for (var i = 2; i < RpBinderData.MaxDepth; i++)
            data.Current.Folders.Add(new RpFolder { Name = $"Node {i}", Parent = i - 1 });
        Assert.That(data.IsValid(), Is.True);
        data.Current.Folders.Add(new RpFolder { Name = "Too deep", Parent = RpBinderData.MaxDepth - 1 });
        Assert.That(data.IsValid(), Is.False);
    }

    [Test]
    public void ImportedFolderCyclesAndUnsafeAssetPathsAreRejected()
    {
        var original = Example();
        var text = Encoding.UTF8.GetString(RpBinderExchange.Serialize(original));
        var rows = text.Split('\n');
        var folder = rows[5].Split('\t');
        Assert.That(folder[0], Is.EqualTo("F"));
        folder[2] = "1";
        rows[5] = string.Join('\t', folder);
        Assert.That(RpBinderExchange.Parse(Encoding.UTF8.GetBytes(string.Join('\n', rows))), Is.Null);

        original.Current.Folders[1].Icon = new RpIcon
        {
            Kind = "texture",
            Value = "/Textures/../../settings.png",
        };
        Assert.That(RpBinderExchange.Parse(RpBinderExchange.Serialize(original)), Is.Null);
    }

    [TestCase("")]
    [TestCase("   ")]
    public void ImportRejectsInvisibleFolderScope(string department)
    {
        var rows = Encoding.UTF8.GetString(RpBinderExchange.Serialize(Example())).Split('\n');
        var folder = rows[5].Split('\t');
        Assert.That(folder[0], Is.EqualTo("F"));
        folder[3] = Convert.ToBase64String(Encoding.UTF8.GetBytes(department));
        rows[5] = string.Join('\t', folder);
        Assert.That(RpBinderExchange.Parse(Encoding.UTF8.GetBytes(string.Join('\n', rows))), Is.Null);
    }

    [TestCase("", "")]
    [TestCase("   ", "")]
    [TestCase("Wave", "text")]
    [TestCase("Wave", "\u0003")]
    public void ImportRejectsInvalidNativeEmotePayload(string emote, string script)
    {
        var rows = Encoding.UTF8.GetString(RpBinderExchange.Serialize(Example())).Split('\n');
        var entry = rows[7].Split('\t');
        Assert.That(entry[0], Is.EqualTo("E"));
        entry[2] = Convert.ToBase64String(Encoding.UTF8.GetBytes(script));
        entry[4] = Convert.ToBase64String(Encoding.UTF8.GetBytes(emote));
        rows[7] = string.Join('\t', entry);
        Assert.That(RpBinderExchange.Parse(Encoding.UTF8.GetBytes(string.Join('\n', rows))), Is.Null);
    }

    [TestCase("SS14-RPB\t8\n")]
    [TestCase("SS14-RPB\t1\nS\t0\t1\t999999\t1\n")]
    [TestCase("SS14-RPB\t1\nS\t0\t1\t2\t1\nD\t@@\n")]
    [TestCase("SS14-RPB\t1\nS\t0\t1\t-1\t1\nP\t\t0\t0\n!!runtime-tag\n")]
    [TestCase("SS14-RPB\t1\nS\t0\t1\t-1\t1\nP\t\t0\t0\n&loop [*loop]\n")]
    public void MalformedVersionsCountsBase64AndForeignGrammarsAreRejected(string input)
        => Assert.That(RpBinderExchange.Parse(Encoding.UTF8.GetBytes(input)), Is.Null);

    [Test]
    public async Task OversizedOrTruncatedFilesDoNotApply()
    {
        using var big = new MemoryStream(new byte[RpBinderExchange.Limit + 1]);
        Assert.That(await RpBinderExchange.ReadStream(big, CancellationToken.None), Is.Null);
        var bytes = RpBinderExchange.Serialize(Example());
        Assert.That(RpBinderExchange.Parse(bytes.Take(bytes.Length - 10).ToArray()), Is.Null);
    }

    [Test]
    public void LegacySharedFolderStaysVisibleForItsMedicalEntries()
    {
        var profile = Example().Current;
        Assert.That(profile.FolderVisible(0, "Medical"), Is.True);
        Assert.That(profile.FolderVisible(0, null), Is.True);
        Assert.That(profile.FolderVisible(1, "Security"), Is.False);
        Assert.That(profile.ContainsFolder(1, 0), Is.True);
    }

    private static RpBinderData Example()
    {
        var data = new RpBinderData { RememberDepartments = true, VisibleDepartments = ["", "Medical"] };
        data.Current.Folders.Add(new RpFolder { Name = "Медблок" });
        data.Current.Folders.Add(new RpFolder
        {
            Name = "Осмотр",
            Parent = 0,
            Department = "Medical",
            Icon = new RpIcon { Kind = "rsi", Value = "/Textures/Objects/Misc/folders.rsi", State = "folder-white" },
        });
        data.Current.Entries.Add(new RpEntry
        {
            Name = "Проверка",
            Folder = 1,
            Department = "Medical",
            Script = "*{кивает|машет рукой}. | 4\nЗдравствуйте!",
            Chord = new RpChord { Key = Keyboard.Key.F9, Ctrl = true },
        });
        return data;
    }
}
