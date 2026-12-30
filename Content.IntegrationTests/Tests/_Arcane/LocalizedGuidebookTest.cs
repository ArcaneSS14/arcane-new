using System.Globalization;
using Content.Client.Guidebook;
using Robust.Shared.ContentPack;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class LocalizedGuidebookTest : GameTest
{
    [TestCase("en-US", false)]
    [TestCase("ru-RU", true)]
    public async Task ResolvesDocumentsInTheActiveLocale(string culture, bool translated)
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
                    Assert.That(text, Is.Not.Empty);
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
