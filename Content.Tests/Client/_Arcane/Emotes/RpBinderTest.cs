using Content.Arcane.Client.Chat.RpBinder;
using NUnit.Framework;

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
    public void ChecksTheLongestNormalizedAlternative()
    {
        var limit = new string('a', 256);
        var oldScript = $"*{{{limit}  *|{limit}b}}";
        Assert.That(RpScript.TryParse(oldScript, 1.5f, out _), Is.False);
        Assert.That(RpScript.TryParse(oldScript, 1.5f, out _, retainLegacyText: true), Is.True);
        Assert.That(RpScript.TryParse($"*{{ok|{limit}*}}", 1.5f, out _), Is.True);
        Assert.That(RpScript.TryParse($"*{{ok|{limit}*}} more", 1.5f, out _), Is.False);
    }

    [TestCase("*:s hello")]
    [TestCase("{Hello|;radio}")]
    [TestCase("{.|Okay!}{s hello|!}")]
    public void RejectsRadioPrefixesBeforePlayback(string input)
        => Assert.That(RpScript.TryParse(input, 1.5f, out _), Is.False);
}
