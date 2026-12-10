using Content.Client._Arcane.Emotes;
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

    [TestCase("*:s hello")]
    [TestCase("{Hello|;radio}")]
    [TestCase("{.|Okay!}{s hello|!}")]
    public void RejectsRadioPrefixesBeforePlayback(string input)
        => Assert.That(RpScript.TryParse(input, 1.5f, out _), Is.False);
}
