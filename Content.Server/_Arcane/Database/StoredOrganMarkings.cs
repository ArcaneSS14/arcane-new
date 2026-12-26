// Arcane-Start
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using Content.Shared.Humanoid;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;

namespace Content.Server.Database;

/// <summary>Protects newer layers and marking metadata when an older editor saves a profile.</summary>
internal static class StoredOrganMarkings
{
    internal static DataNode ReadKnownLayers(JsonElement document)
    {
        var node = document.ToDataNode();
        if (node is not MappingDataNode organs)
            return node;

        foreach (var layers in organs.Children.Values.OfType<MappingDataNode>())
        {
            foreach (var (key, value) in layers.Children.ToArray())
            {
                if (!IsKnownLayer(key))
                {
                    layers.Remove(key);
                    continue;
                }

                if (value is not SequenceDataNode markings)
                    continue;
                foreach (var marking in markings.OfType<MappingDataNode>())
                {
                    foreach (var field in marking.Children.Keys.Where(field => !IsKnownMarkingField(field)).ToArray())
                        marking.Remove(field);
                }
            }
        }

        return node;
    }

    internal static JsonDocument WriteKeepingUnknownLayers(DataNode updated, JsonDocument? stored,
        IReadOnlySet<(string Organ, string Layer)>? editedLayers = null)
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
                    if (IsKnownLayer(layer.Name)
                        && (editedLayers is null || editedLayers.Contains((organ.Name, layer.Name))))
                    {
                        if (organs[organ.Name] is JsonObject editedOrgans && editedOrgans[layer.Name] is JsonArray edited)
                            PreserveMarkingFields(layer.Value, edited);
                        continue;
                    }

                    if (organs[organ.Name] is not JsonObject layers)
                        organs[organ.Name] = layers = new JsonObject();

                    layers[layer.Name] = JsonNode.Parse(layer.Value.GetRawText());
                }
            }
        }

        return JsonSerializer.SerializeToDocument(node);
    }

    private static void PreserveMarkingFields(JsonElement oldLayer, JsonArray edited)
    {
        if (oldLayer.ValueKind != JsonValueKind.Array)
            return;

        var old = oldLayer.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object).ToArray();
        foreach (var item in old)
        {
            var extras = item.EnumerateObject().Where(field => !IsKnownMarkingField(field.Name)).ToArray();
            if (extras.Length == 0)
                continue;
            if (!item.TryGetProperty("markingId", out var idField) || idField.ValueKind != JsonValueKind.String)
                throw new ProfileEditConflictException();
            var id = idField.GetString();
            var matches = edited.OfType<JsonObject>().Where(marking => marking["markingId"] is JsonValue value
                && value.TryGetValue<string>(out var newId) && newId == id).ToArray();
            if (matches.Length == 0)
                continue; // Removing the marking itself also removes its metadata.
            if (matches.Length != 1 || old.Count(marking => marking.TryGetProperty("markingId", out var other)
                    && other.ValueKind == JsonValueKind.String && other.GetString() == id) != 1)
                throw new ProfileEditConflictException();

            foreach (var extra in extras)
                matches[0][extra.Name] = JsonNode.Parse(extra.Value.GetRawText());
        }
    }

    private static bool IsKnownMarkingField(string name)
        => name is "markingId" or "markingColor" or "isChildMarking" or "forced" or "pixelPaint";

    private static bool IsKnownLayer(string name)
        => Enum.TryParse<HumanoidVisualLayers>(name, out var layer) && Enum.IsDefined(layer);
}
// Arcane-End
