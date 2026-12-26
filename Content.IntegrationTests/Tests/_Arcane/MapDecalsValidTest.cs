using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.IntegrationTests.Utility;
using Content.Shared.Decals;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests._Arcane;

/// <summary>
/// Verifies that every serialized decal entry across shipped maps references an existing DecalPrototype.
/// </summary>
[TestFixture, Category("MapTests")]
public sealed class MapDecalsValidTest : GameTest
{
    private static readonly ResPath[] AllMapFiles = GameDataScrounger.FilesInDirectoryInVfs("/Maps", "*.yml");

    [Test]
    public async Task AllMapDecalsReferenceExistingPrototypes()
    {
        await Server.WaitAssertion(() =>
        {
            var resMan = Server.ResolveDependency<IResourceManager>();
            var missing = new List<string>();

            foreach (var mapPath in AllMapFiles)
            {
                if (mapPath.CanonPath.Contains("/Test/", StringComparison.OrdinalIgnoreCase))
                    continue;

                using var stream = resMan.ContentFileRead(mapPath);
                using var reader = new StreamReader(stream);
                var yaml = new YamlStream();
                yaml.Load(reader);

                if (yaml.Documents.Count == 0 || yaml.Documents[0].RootNode is not YamlMappingNode root)
                    continue;

                if (!root.Children.TryGetValue(new YamlScalarNode("entities"), out var entitiesNode) ||
                    entitiesNode is not YamlSequenceNode entitiesSeq)
                {
                    continue;
                }

                var invalidOnMap = new HashSet<string>(StringComparer.Ordinal);
                foreach (var protoGroup in entitiesSeq.OfType<YamlMappingNode>())
                {
                    if (!protoGroup.Children.TryGetValue(new YamlScalarNode("entities"), out var groupEntities) ||
                        groupEntities is not YamlSequenceNode groupSeq)
                    {
                        continue;
                    }

                    foreach (var entity in groupSeq.OfType<YamlMappingNode>())
                    {
                        if (!entity.Children.TryGetValue(new YamlScalarNode("components"), out var compsNode) ||
                            compsNode is not YamlSequenceNode compsSeq)
                        {
                            continue;
                        }

                        foreach (var comp in compsSeq.OfType<YamlMappingNode>())
                        {
                            if (!comp.Children.TryGetValue(new YamlScalarNode("type"), out var typeNode) ||
                                typeNode is not YamlScalarNode { Value: "DecalGrid" })
                            {
                                continue;
                            }

                            if (!comp.Children.TryGetValue(new YamlScalarNode("chunkCollection"), out var collectionNode) ||
                                collectionNode is not YamlMappingNode collectionMap ||
                                !collectionMap.Children.TryGetValue(new YamlScalarNode("nodes"), out var nodesNode) ||
                                nodesNode is not YamlSequenceNode nodesSeq)
                            {
                                continue;
                            }

                            foreach (var entry in nodesSeq.OfType<YamlMappingNode>())
                            {
                                if (!entry.Children.TryGetValue(new YamlScalarNode("node"), out var nodeData) ||
                                    nodeData is not YamlMappingNode nodeMap ||
                                    !nodeMap.Children.TryGetValue(new YamlScalarNode("id"), out var idNode) ||
                                    idNode is not YamlScalarNode { Value: { } decalId })
                                {
                                    continue;
                                }

                                if (!SProtoMan.HasIndex<DecalPrototype>(decalId))
                                    invalidOnMap.Add(decalId);
                            }
                        }
                    }
                }

                if (invalidOnMap.Count > 0)
                    missing.Add($"{mapPath}: {string.Join(", ", invalidOnMap.Order(StringComparer.Ordinal))}");
            }

            Assert.That(missing, Is.Empty, $"Found unknown decal prototypes in maps:\n{string.Join("\n", missing)}");
        });
    }
}
