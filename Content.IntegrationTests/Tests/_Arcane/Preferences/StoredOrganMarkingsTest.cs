using System.Text.Json;
using Content.Server.Database;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.IntegrationTests.Tests._Arcane.Preferences;

[TestFixture]
public sealed class StoredOrganMarkingsTest
{
    [Test]
    public void EditingKnownLayersPreservesUnknownLayersAndTheirOrgan()
    {
        using var stored = JsonDocument.Parse("""
            {"Chest":{"Chest":["old-known"],"FutureChest":["keep-me"]},"FutureOrgan":{"FutureLayer":["also-keep-me"]}}
            """);
        var readable = (MappingDataNode) StoredOrganMarkings.ReadKnownLayers(stored.RootElement);
        Assert.That(((MappingDataNode) readable["Chest"]).ContainsKey("Chest"), Is.True);
        Assert.That(((MappingDataNode) readable["Chest"]).ContainsKey("FutureChest"), Is.False);
        Assert.That(((MappingDataNode) readable["FutureOrgan"]).ContainsKey("FutureLayer"), Is.False);

        using var edited = JsonDocument.Parse("""{"Chest":{"Chest":["new-known"]}}""");
        using var written = StoredOrganMarkings.WriteKeepingUnknownLayers(edited.RootElement.ToDataNode(), stored);
        Assert.That(written.RootElement.GetProperty("Chest").GetProperty("Chest")[0].GetString(), Is.EqualTo("new-known"));
        Assert.That(written.RootElement.GetProperty("Chest").GetProperty("FutureChest")[0].GetString(), Is.EqualTo("keep-me"));
        Assert.That(written.RootElement.GetProperty("FutureOrgan").GetProperty("FutureLayer")[0].GetString(), Is.EqualTo("also-keep-me"));
    }
}
