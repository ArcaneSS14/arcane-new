using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using NUnit.Framework;
using YamlDotNet.RepresentationModel;

namespace Content.Tests.Shared._Arcane.Forensics;

[TestFixture]
public sealed class DetectiveResourcesTest
{
    private const string CameraLoadout = "ArcaneDetectiveTravelCamera";
    private const string GuideDirectory = "/ServerInfo/_Arcane/Guidebook/Security/";
    private static readonly Regex GuideLinks = new("""\[textlink="[^"]+" link="([^"]+)"\]""", RegexOptions.CultureInvariant);

    [Test]
    public void TravelCameraIsOfferedInTheSharedOptionalTrinketGroup()
    {
        var group = Find("LoadoutGroups", "Trinkets");
        var extension = Find("Trinkets", "Trinkets");
        var roles = ReadYaml("RoleLoadouts").ToDictionary(node => Scalar(node, "id"));
        var camera = Find("Loadouts", CameraLoadout);

        Assert.Multiple(() =>
        {
            foreach (var role in new[] { "JobDetective", "JobPassenger", "JobStationEngineer" })
                Assert.That(Sequence(roles[role], "groups"), Does.Contain("Trinkets"), role);

            Assert.That(Sequence(roles["JobDetective"], "groups"), Does.Contain("DetectiveJobTrinkets"));
            Assert.That(Scalar(group, "minLimit"), Is.EqualTo("0"));
            Assert.That(Scalar(group, "maxLimit"), Is.EqualTo("3"));
            Assert.That(Sequence(group, "loadouts").Concat(Sequence(extension, "loadouts"))
                .Count(id => id == CameraLoadout), Is.EqualTo(1));
            Assert.That(Sequence((YamlMappingNode) camera.Children[new YamlScalarNode("storage")], "back"),
                Is.EqualTo(new[] { "TravelCamera" }));
        });
    }

    [Test]
    public void ForensicsHubLinksToItsLocalizedItemGuides()
    {
        var hub = Find("Forensics", "Forensics");
        var security = Find("Security", "Security");
        var securityPatch = Find("Forensics", "Security");
        var entries = new[] { "Board", "Evidence", "Items", "Photography" }.SelectMany(ReadYaml)
            .Append(hub)
            .ToDictionary(node => Scalar(node, "id"));

        var securityChildren = Sequence(security, "children").ToHashSet();
        foreach (var change in ((YamlSequenceNode) securityPatch.Children[new YamlScalarNode("children")]).Children.Cast<YamlScalarNode>())
        {
            if (change.Tag.ToString() == "!Remove")
                securityChildren.Remove(change.Value!);
            else
                securityChildren.Add(change.Value!);
        }

        var children = Sequence(hub, "children").ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(securityChildren, Does.Contain("Forensics").And.Contain("ArcaneScenePhotography"));
            Assert.That(securityChildren, Does.Not.Contain("ArcaneEvidenceHandlingGuide").And.Not.Contain("ArcaneDetectiveBoardGuide"));
            Assert.That(children, Does.Contain("ArcaneDetectiveBoardGuide").And.Not.Contain("ArcaneScenePhotography"));

            foreach (var culture in new[] { "en-US", "ru-RU" })
            {
                var hubDocument = ReadGuide(hub, culture);
                var hubLinks = Links(hubDocument).ToHashSet();
                foreach (var child in children)
                {
                    Assert.That(hubLinks, Does.Contain(child), $"{culture}: missing hub link");
                    var document = ReadGuide(entries[child], culture);
                    Assert.That(Links(document), Does.Contain("Forensics"), $"{culture}: {child}");
                    foreach (var link in Links(document))
                        Assert.That(entries.ContainsKey(link), Is.True, $"{culture}: {child} links to {link}");
                }

                foreach (var link in hubLinks)
                    Assert.That(entries.ContainsKey(link), Is.True, $"{culture}: hub links to {link}");

                foreach (var id in new[] { "Forensics", "ArcaneDetectiveBoardGuide", "ArcaneScenePhotography",
                             "ArcaneForensicEquipmentGuide", "ArcaneDetectiveWalkthrough", "ArcaneDetectiveBugGuide",
                             "ArcaneBloodTrakGuide", "ArcaneForensicControlGuide" })
                    Assert.That(ReadGuide(entries[id], culture).Descendants("GuideEntityEmbed"), Is.Not.Empty,
                        $"{culture}: {id}");
            }
        });
    }

    [Test]
    public void ResearchAndFabricatorCatalogsListDetectiveEquipment()
    {
        string[] supplies =
        [
            "ForensicPad", "ArcaneFingerprintLift", "ArcaneFiberCollector", "ArcaneBloodSwab",
            "TapeRecorder", "ArcaneDetectiveBug", "ArcaneDetectiveReceiver",
        ];
        var technology = Find("SecurityResearch", "SecurityEquipment");
        var unlocks = Sequence(technology, "recipeUnlocks").ToArray();
        var recipePacks = ReadYaml("ForensicRecipes").Concat(ReadYaml("SecurityPacks"))
            .Where(node => Scalar(node, "type") == "latheRecipePack")
            .ToDictionary(node => Scalar(node, "id"));

        foreach (var (asset, id) in new[]
                 {
                     ("LatheExtensions", "SecurityTechFab"),
                     ("LatheExtensions", "Protolathe"),
                     ("GoobLatheExtensions", "ScienceTechFab"),
                 })
        {
            var lathe = Component(Find(asset, id), "Lathe");
            var packs = OptionalSequence(lathe, "staticPacks").Concat(Sequence(lathe, "dynamicPacks"));
            if (id == "SecurityTechFab")
            {
                var defaults = Component(Find("Lathes", id), "Lathe");
                // The pad comes from the existing security pack, not the forensic partial.
                packs = packs.Concat(Sequence(defaults, "dynamicPacks"));
            }

            var recipes = packs.Where(recipePacks.ContainsKey).SelectMany(pack => Sequence(recipePacks[pack], "recipes"));
            Assert.That(recipes, Is.SupersetOf(supplies), id);
        }

        Assert.That(unlocks, Is.SupersetOf(supplies));
    }

    [Test]
    public void MicroscopeCargoOrderContainsNoFieldEquipment()
    {
        var order = Find("ForensicCatalog", "ArcaneForensicMicroscopeSupply");
        Assert.That(Scalar(order, "type"), Is.EqualTo("cargoProduct"));
        Assert.That(Scalar(order, "group"), Is.EqualTo("market"));

        var crate = Find("ForensicCatalog", Scalar(order, "product"));
        var fill = Component(crate, "EntityTableContainerFill");
        var containers = (YamlMappingNode) fill.Children[new YamlScalarNode("containers")];
        var storage = (YamlMappingNode) containers.Children[new YamlScalarNode("entity_storage")];
        Assert.That(storage.Tag.ToString(), Is.EqualTo("!type:AllSelector"));
        var items = (YamlSequenceNode) storage.Children[new YamlScalarNode("children")];
        var packed = items.Children.Cast<YamlMappingNode>().Single();

        Assert.That(Scalar(packed, "id"), Is.EqualTo("ArcaneForensicMicroscopeFlatpack"));
        if (packed.Children.ContainsKey(new YamlScalarNode("amount")))
            Assert.That(Scalar(packed, "amount"), Is.EqualTo("1"));
    }

    private static YamlMappingNode Component(YamlMappingNode prototype, string type)
        => ((YamlSequenceNode) prototype.Children[new YamlScalarNode("components")])
            .Children.Cast<YamlMappingNode>().Single(component => Scalar(component, "type") == type);

    private static IEnumerable<string> OptionalSequence(YamlMappingNode node, string key)
        => node.Children.ContainsKey(new YamlScalarNode(key)) ? Sequence(node, key) : Array.Empty<string>();

    private static YamlMappingNode Find(string asset, string id)
        => ReadYaml(asset).Single(node => Scalar(node, "id") == id);

    private static IEnumerable<YamlMappingNode> ReadYaml(string asset)
    {
        using var stream = OpenResource($"DetectiveReview.{asset}.yml");
        using var reader = new StreamReader(stream);
        var yaml = new YamlStream();
        yaml.Load(reader);
        return ((YamlSequenceNode) yaml.Documents.Single().RootNode).Children.Cast<YamlMappingNode>();
    }

    private static string Scalar(YamlMappingNode node, string key)
        => ((YamlScalarNode) node.Children[new YamlScalarNode(key)]).Value!;

    private static IEnumerable<string> Sequence(YamlMappingNode node, string key)
        => ((YamlSequenceNode) node.Children[new YamlScalarNode(key)]).Children.Cast<YamlScalarNode>()
            .Select(child => child.Value!);

    private static XDocument ReadGuide(YamlMappingNode entry, string culture)
    {
        var path = Scalar(entry, "text");
        Assert.That(path, Does.StartWith(GuideDirectory));
        using var resource = OpenResource($"DetectiveReview.{culture}.{path[GuideDirectory.Length..]}");
        return XDocument.Load(resource);
    }

    private static IEnumerable<string> Links(XDocument doc)
        => GuideLinks.Matches(doc.Root!.Value).Select(match => match.Groups[1].Value);

    private static Stream OpenResource(string name)
    {
        var assembly = typeof(DetectiveResourcesTest).Assembly;
        var id = assembly.GetManifestResourceNames().SingleOrDefault(resource => resource.Replace('\\', '/') == name);
        return (id == null ? null : assembly.GetManifestResourceStream(id))
            ?? throw new InvalidOperationException($"Missing embedded detective resource: {name}");
    }
}
