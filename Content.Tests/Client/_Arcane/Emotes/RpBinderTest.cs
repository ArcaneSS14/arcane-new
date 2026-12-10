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

    [TestCase(";hello")]
    [TestCase("* ;hello")]
    [TestCase("*:s hello")]
    [TestCase("*.c hello")]
    [TestCase("*.; hello")]
    [TestCase("{Hello|;radio}")]
    [TestCase("*{waves|+call}")]
    [TestCase("{.|Okay!}{s hello|!}")]
    [TestCase("*{*|waves}")]
    public void RejectsEveryNonLocalOrEmptyAlternativeBeforePlayback(string input)
    {
        Assert.That(RpScript.TryParse(input, 1.5f, out _), Is.False);
        Assert.That(RpScript.TryParse(input, 1.5f, out _, new Random(12)), Is.False);
    }

    [TestCase("...продолжайте.", false, "...продолжайте.")]
    [TestCase("*...кивает.*", true, "...кивает.")]
    [TestCase("*{*|waves} slowly", true, "waves slowly")]
    [TestCase("Hello; continue.", false, "Hello; continue.")]
    public void PreservesLocalPunctuationAndNonEmptyAction(string input, bool emote, string expected)
    {
        Assert.That(RpScript.TryParse(input, 1.5f, out var lines), Is.True);
        Assert.That(lines.Single(), Is.EqualTo(new RpLine(emote, expected, 1.5f)));
    }

    [TestCase("")]
    [TestCase("   ")]
    public void RejectsInvisibleFolderScopesAndEmptyNativeEmoteIds(string whitespace)
    {
        var data = new RpBinderData();
        data.Current.Folders.Add(new RpFolder { Name = "Folder", Department = whitespace });
        Assert.That(data.IsValid(), Is.False);
        data.Current.Folders[0].Department = null;
        data.Current.Entries.Add(new RpEntry { Name = "Emote", Emote = whitespace });
        Assert.That(data.IsValid(), Is.False);
        data.Current.Entries[0].Emote = "Wave";
        Assert.That(data.IsValid(), Is.True);
        data.Current.Entries[0].Script = "Script";
        Assert.That(data.IsValid(), Is.False);
    }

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
    public void DepartmentShortcutsOnlyConflictWhenTheyCanBeUsedTogether()
    {
        var data = new RpBinderData();
        var chord = new RpChord { Key = Keyboard.Key.F9 };
        var medical = new RpEntry { Name = "Pulse", Script = "Hi!", Department = "Medical", Chord = chord };
        var security = new RpEntry { Name = "Briefing", Script = "Hi!", Department = "Security", Chord = chord };
        data.Current.Entries.AddRange(new[] { medical, security });

        Assert.That(data.IsValid(), Is.True);
        Assert.That(medical.IsAvailableIn("Medical"), Is.True);
        Assert.That(medical.IsAvailableIn("Security"), Is.False);
        Assert.That(medical.IsAvailableIn(null), Is.False);
        var general = new RpEntry { Name = "Greeting", Script = "Hi!", Chord = chord };
        Assert.That(general.IsAvailableIn(null), Is.True);
        Assert.That(general.IsAvailableIn("Security"), Is.True);

        medical.Department = "Security";
        Assert.That(data.IsValid(), Is.False);
        medical.Department = "Medical";
        data.Current.Entries.Add(general);
        Assert.That(data.IsValid(), Is.False);
        data.Current.Entries.Remove(general);
        data.Current.Entries.Insert(0, general);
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
