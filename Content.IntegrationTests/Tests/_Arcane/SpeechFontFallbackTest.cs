// Arcane-Start
using System.Text;
using Content.Client.Resources;
using Content.IntegrationTests.Fixtures;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class SpeechFontFallbackTest : GameTest
{
    [TestCase("LDFComicSans")]
    [TestCase("LDFComicSansBold")]
    public async Task ComicSpeechFontPreservesCyrillicAndLatinGlyphs(string fontId)
    {
        await Client.WaitAssertion(() =>
        {
            var markup = FormattedMessage.FromMarkupOrThrow($"[font=\"{fontId}\" size=12]Привет, Ёж! Hello![/font]");
            var context = new MarkupDrawingContext();
            var handler = Client.ResolveDependency<MarkupTagManager>().GetMarkupTagHandler("font");
            Assert.That(handler, Is.Not.Null);
            handler.PushDrawContext(markup[0], context);

            var font = context.Font.Peek();
            var cache = Client.ResolveDependency<IResourceCache>();
            var prototype = Client.ResolveDependency<IPrototypeManager>().Index<FontPrototype>(fontId);
#pragma warning disable CS0618 // The existing speech markup identifies its primary font by prototype.
            var primary = cache.GetFont(prototype.Path, 12);
#pragma warning restore CS0618
            foreach (var rune in "Привет, Ёж! Hello!".EnumerateRunes())
            {
                if (Rune.IsWhiteSpace(rune))
                    continue;

                var metrics = font.GetCharMetrics(rune, 1, fallback: false);
                Assert.That(metrics, Is.Not.Null, $"Missing glyph {rune} in {fontId} speech markup.");
                if (rune.IsAscii)
                    Assert.That(metrics, Is.EqualTo(primary.GetCharMetrics(rune, 1, fallback: false)),
                        $"Primary {fontId} glyph {rune} was replaced.");
            }

            handler.PopDrawContext(markup[0], context);
            Assert.That(context.Font, Is.Empty);

            handler.PushDrawContext(markup[0], context);
            Assert.That(context.Font.Peek(), Is.SameAs(font), $"Expected cached stacked font for {fontId}.");
            handler.PopDrawContext(markup[0], context);
            Assert.That(context.Font, Is.Empty);
        });
    }
}
// Arcane-End
