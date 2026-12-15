using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Content.Client.Guidebook;
using Content.Client.Guidebook.Controls;
using Content.Client.Guidebook.Richtext;
using Content.Shared.Guidebook;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed partial class LocalizedGuidebookTest : GameTest
{
    [GeneratedRegex("""\[textlink="[^"]+" link="([^"]+)"\]""")]
    private static partial Regex GuideLinks();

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
                var prototypes = Client.ResolveDependency<IPrototypeManager>();
                foreach (var name in new[] { "DetectiveBoard", "ScenePhotography", "EvidenceHandling", "ForensicEquipment", "DetectiveWalkthrough", "DetectiveBug", "BloodTrak", "ForensicControl" })
                {
                    var path = parser.ResolveDocumentPath(new ResPath($"/ServerInfo/_Arcane/Guidebook/Security/{name}.xml"));
                    if (culture == "ru-RU")
                        Assert.That(path.ToString(), Does.Contain("/ru-RU/"));

                    var text = resources.ContentFileReadAllText(path);
                    Assert.That(text, Does.Contain("<GuideEntityEmbed"));
                    foreach (Match link in GuideLinks().Matches(text))
                        Assert.That(prototypes.HasIndex<GuideEntryPrototype>(link.Groups[1].Value), Is.True, link.Value);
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

    [TestCase("en-US")]
    [TestCase("ru-RU")]
    public async Task ContextualHelpLinksNavigateOutsideTheInitialArticle(string culture)
    {
        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var previousCulture = loc.DefaultCulture!;
            try
            {
                loc.SetCulture(CultureInfo.GetCultureInfo(culture));
                ProtoId<GuideEntryPrototype> board = "ArcaneDetectiveBoardGuide";
                ProtoId<GuideEntryPrototype> evidence = "Forensics";
                ProtoId<GuideEntryPrototype> walkthrough = "ArcaneDetectiveWalkthrough";
                ProtoId<GuideEntryPrototype> camera = "ArcaneScenePhotography";
                ProtoId<GuideEntryPrototype> bug = "ArcaneDetectiveBugGuide";

                using var guide = new GuidebookWindow();
                guide.UpdateGuides(new() { [board] = prototypes.Index(board) }, [board], selected: board);
                Assert.That(guide.Selected, Is.EqualTo(board));

                guide.HandleClick(evidence);
                Assert.That(guide.Selected, Is.EqualTo(evidence));
                guide.HandleClick(walkthrough);
                Assert.That(guide.Selected, Is.EqualTo(walkthrough));
                guide.HandleClick(bug);
                Assert.That(guide.Selected, Is.EqualTo(bug));
                guide.HandleClick(camera);
                Assert.That(guide.Selected, Is.EqualTo(camera));
                guide.HandleClick(board);
                Assert.That(guide.Selected, Is.EqualTo(board));
            }
            finally
            {
                loc.SetCulture(previousCulture);
            }
        });
    }

    [TestCase("en-US")]
    [TestCase("ru-RU")]
    public async Task ForensicsHubListsItsLocalizedItemGuidesWithoutMovingTheCamera(string culture)
    {
        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var parser = Client.ResolveDependency<DocumentParsingManager>();
            var resources = Client.ResolveDependency<IResourceManager>();
            var previousCulture = loc.DefaultCulture!;
            try
            {
                loc.SetCulture(CultureInfo.GetCultureInfo(culture));
                ProtoId<GuideEntryPrototype> securityId = "Security";
                ProtoId<GuideEntryPrototype> hubId = "Forensics";
                ProtoId<GuideEntryPrototype> cameraId = "ArcaneScenePhotography";
                ProtoId<GuideEntryPrototype> oldHubId = "ArcaneEvidenceHandlingGuide";
                ProtoId<GuideEntryPrototype> boardId = "ArcaneDetectiveBoardGuide";
                var security = prototypes.Index(securityId);
                var hub = prototypes.Index(hubId);
                Assert.That(security.Children, Does.Contain(hubId).And.Contain(cameraId));
                Assert.That(security.Children, Does.Not.Contain(oldHubId).And.Not.Contain(boardId));
                Assert.That(hub.Children, Does.Contain(boardId).And.Not.Contain(cameraId));
                Assert.That(hub.Children.Count, Is.GreaterThanOrEqualTo(40));

                var hubText = resources.ContentFileReadAllText(parser.ResolveDocumentPath(hub.Text));
                var links = GuideLinks().Matches(hubText).Select(link => link.Groups[1].Value).ToHashSet();
                foreach (var child in hub.Children)
                {
                    Assert.That(links, Does.Contain(child.Id), child.Id);
                    var path = parser.ResolveDocumentPath(prototypes.Index(child).Text);
                    if (culture == "ru-RU")
                        Assert.That(path.ToString(), Does.Contain("/ru-RU/"), child.Id);

                    var text = resources.ContentFileReadAllText(path);
                    Assert.That(text, Does.Contain("link=\"Forensics\""), child.Id);
                    foreach (Match link in GuideLinks().Matches(text))
                        Assert.That(prototypes.HasIndex<GuideEntryPrototype>(link.Groups[1].Value), Is.True, link.Value);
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
