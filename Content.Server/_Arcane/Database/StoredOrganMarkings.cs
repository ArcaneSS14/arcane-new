// Arcane-Start
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Content.Shared.Humanoid;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.Server.Database;

/// <summary>Allows an older build to edit the layers it knows without discarding newer stored layers.</summary>
internal static class StoredOrganMarkings
{
    internal static DataNode ReadKnownLayers(JsonElement document)
    {
        var node = document.ToDataNode();
        if (node is not MappingDataNode organs)
            return node;

        foreach (var layers in organs.Children.Values.OfType<MappingDataNode>())
        {
            foreach (var key in layers.Children.Keys.Where(key => !IsKnownLayer(key)).ToArray())
                layers.Remove(key);
        }

        return node;
    }

    internal static JsonDocument WriteKeepingUnknownLayers(DataNode updated, JsonDocument? stored)
    {
        var node = updated.ToJsonNode();
        if (node is JsonObject organs && stored?.RootElement is { ValueKind: JsonValueKind.Object } old)
        {
            foreach (var organ in old.EnumerateObject())
            {
                if (organ.Value.ValueKind != JsonValueKind.Object)
                    continue;

                foreach (var layer in organ.Value.EnumerateObject())
                {
                    if (IsKnownLayer(layer.Name))
                        continue;

                    if (organs[organ.Name] is not JsonObject layers)
                        organs[organ.Name] = layers = new JsonObject();

                    layers[layer.Name] = JsonNode.Parse(layer.Value.GetRawText());
                }
            }
        }

        return JsonSerializer.SerializeToDocument(node);
    }

    private static bool IsKnownLayer(string name)
        => Enum.TryParse<HumanoidVisualLayers>(name, out var layer) && Enum.IsDefined(layer);
}
// Arcane-End
