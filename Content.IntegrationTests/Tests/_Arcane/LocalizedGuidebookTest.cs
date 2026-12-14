using System.Globalization;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Richtext;
using Robust.Shared.ContentPack;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class LocalizedGuidebookTest : GameTest
{
    [TestCase("en-US")]
    [TestCase("ru-RU")]
    public async Task CameraAndEvidenceGuidesRenderTheirEmbeddedItems(string culture)
    {
        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var parser = Client.ResolveDependency<DocumentParsingManager>();
            var resources = Client.ResolveDependency<IResourceManager>();
            var previousCulture = loc.DefaultCulture!;
            try
            {
                loc.SetCulture(CultureInfo.GetCultureInfo(culture));
                foreach (var name in new[] { "DetectiveBoard", "ScenePhotography" })
                {
                    var path = parser.ResolveDocumentPath(new ResPath($"/ServerInfo/_Arcane/Guidebook/Security/{name}.xml"));
                    if (culture == "ru-RU")
                        Assert.That(path.ToString(), Does.Contain("/ru-RU/"));

                    var text = resources.ContentFileReadAllText(path);
                    Assert.That(text, Does.Contain("<GuideEntityEmbed"));
                    using var document = new Document();
                    Assert.That(parser.TryAddMarkup(document, text), Is.True, $"{culture}: {path}");
                }
            }
            finally
            {
                loc.SetCulture(previousCulture);
            }
        });
    }

    [TestCase("en-US", "Fireball", false)]
    [TestCase("ru-RU", "Огненный шар", true)]
    public async Task ResolvesDocumentsInTheActiveLocale(string culture, string fireball, bool translated)
    {
        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var parser = Client.ResolveDependency<DocumentParsingManager>();
            var resources = Client.ResolveDependency<IResourceManager>();
            var previousCulture = loc.DefaultCulture!;
            var wizard = new ResPath("/ServerInfo/_Goobstation/Guidebook/Antagonist/WizardSpells.xml");
            var translation = new ResPath("/ServerInfo/_Arcane/Guidebook/ru-RU/_Goobstation/Guidebook/Antagonist/WizardSpells.xml");
            var traumaRules = new ResPath("/ServerInfo/_Trauma/Guidebook/ServerRules/Rules.xml");

            try
            {
                loc.SetCulture(CultureInfo.GetCultureInfo(culture));
                var path = parser.ResolveDocumentPath(wizard);
                var text = resources.ContentFileReadAllText(path);

                Assert.Multiple(() =>
                {
                    Assert.That(path, Is.EqualTo(translated ? translation : wizard));
                    Assert.That(text, Does.Contain(fireball));
                    Assert.That(text, Does.Contain("6/4/2"));
                    Assert.That(parser.ResolveDocumentPath(traumaRules), Is.EqualTo(traumaRules));
                });
            }
            finally
            {
                loc.SetCulture(previousCulture);
            }
        });
    }
}
