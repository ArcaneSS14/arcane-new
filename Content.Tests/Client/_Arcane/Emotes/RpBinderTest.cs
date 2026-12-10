using System;
using System.Linq;
using Content.Client._Arcane.Emotes;
using NUnit.Framework;
using Robust.Client.Input;

namespace Content.Tests.Client._Arcane.Emotes;

[TestFixture]
public sealed class RpBinderTest
{
    [Test]
    public void SeparatesActionsSpeechAndExplicitLinePauses()
    {
        Assert.That(RpScript.TryParse("*кивает.* | 4\r\n\r\nДоброе утро!", 1.5f, out var lines), Is.True);
        Assert.That(lines, Is.EqualTo(new[] { new RpLine(true, "кивает.", 4f), new RpLine(false, "Доброе утро!", 1.5f) }));
    }

    [Test]
    public void PipesInsideAlternativesAreNotTimingSeparators()
    {
        for (var seed = 0; seed < 10; seed++)
        {
            Assert.That(RpScript.TryParse("*{waves|nods} {quickly|slowly} | 3,5", 2f, out var lines, new Random(seed)), Is.True);
            Assert.That(lines.Single().Text, Is.AnyOf("waves quickly", "nods quickly", "waves slowly", "nods slowly"));
            Assert.That(lines.Single().Pause, Is.EqualTo(3.5f));
        }
    }

    [TestCase("")]
    [TestCase("*")]
    [TestCase("{waves}")]
    [TestCase("{waves|}")]
    [TestCase("{waves|nods")]
    [TestCase("{{wave}|nod}")]
    [TestCase("waves | -2")]
    [TestCase("waves | 0.1")]
    [TestCase("waves | 31")]
    [TestCase("waves | NaN")]
    [TestCase("waves | 2e0")]
    [TestCase("waves\u0000")]
    public void RejectsMalformedOrUnboundedSequences(string input)
        => Assert.That(RpScript.TryParse(input, 1.5f, out _), Is.False);

    [Test]
    public void ChecksTheLongestAlternativeAtSaveTime()
    {
        var input = $"short {{okay|{new string('x', 256)}}}";
        Assert.That(RpScript.TryParse(input, 1.5f, out _), Is.False);
        Assert.That(RpScript.TryParse(string.Join('\n', Enumerable.Repeat("hi", 13)), 1.5f, out _), Is.False);
    }

    [Test]
    public void ShortcutsCanRepeatAcrossProfilesButNotWithinOne()
    {
        var data = new RpBinderData();
        var chord = new RpChord { Key = Keyboard.Key.NumpadNum2, Alt = true };
        var first = new RpEntry { Name = "First", Script = "Hi!", Chord = chord };
        var second = new RpEntry { Name = "Second", Script = "Hello!", Chord = chord };
        data.Profiles.Add(new RpProfile { Entries = [second] });
        data.Current.Entries.Add(first);
        Assert.That(data.IsValid(), Is.True);
        data.Current.Entries.Add(second);
        Assert.That(data.IsValid(), Is.False);
    }

    [Test]
    public void RejectsStaleFolderReferencesAndUnsupportedKeys()
    {
        var data = new RpBinderData();
        var entry = new RpEntry { Name = "Test", Script = "Hi!", Folder = 0 };
        data.Current.Entries.Add(entry);
        Assert.That(data.IsValid(), Is.False);
        data.Current.Folders.Add(new RpFolder { Name = "Folder" });
        Assert.That(data.IsValid(), Is.True);
        entry.Chord = new RpChord { Key = Keyboard.Key.MouseLeft };
        Assert.That(data.IsValid(), Is.False);
    }
}
