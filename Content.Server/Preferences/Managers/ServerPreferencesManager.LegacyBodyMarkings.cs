// Arcane-Start
using System.Linq;
using Content.Server.Database;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server.Preferences.Managers;

public sealed partial class ServerPreferencesManager
{
    /// <summary>
    /// Reconciles the old flat body projection with the organ representation. Existing
    /// occurrences retain their organ and metadata; only known default-organ entries
    /// can be removed by an old editor which cannot represent arbitrary organs.
    /// </summary>
    private void ReconcileLegacyBodyMarkings(Profile profile, ProtoId<SpeciesPrototype> species,
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> organs)
    {
        if (profile.Markings is not { } document || TryDeserialize<List<string>>(document) is not { } raw)
            return;

        var legacy = new List<Marking>();
        foreach (var value in raw)
        {
            // A malformed companion must not turn a partial parse into a deletion.
            Marking? parsed;
            try
            {
                if (value == null || (parsed = Marking.ParseFromDbString(value)) == null)
                    return;
            }
            catch (ArgumentException)
            {
                return;
            }
            var marking = parsed.Value;
            if (string.IsNullOrEmpty(marking.MarkingId.Id))
                return;
            if (_marking.TryGetMarking(marking, out var prototype)
                && prototype.BodyPart is HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair)
                continue;
            legacy.Add(marking);
        }

        var expectedOrgans = _marking.GetMarkingData(species)
            .SelectMany(pair => pair.Value.Layers.Select(layer => (layer, pair.Key)))
            .ToDictionary(pair => pair.layer, pair => pair.Key);
        var entries = new List<LegacyBodyEntry>();
        foreach (var (organ, layers) in organs)
        foreach (var (layer, markings) in layers)
        {
            if (layer is HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair)
                continue;
            foreach (var marking in markings)
            {
                var removable = expectedOrgans.TryGetValue(layer, out var expected) && expected == organ
                    && _marking.TryGetMarking(marking, out var prototype) && prototype.BodyPart == layer;
                entries.Add(new LegacyBodyEntry(organ, layer, marking, removable));
            }
        }

        var used = new bool[legacy.Count];
        // Reserve exact occurrences before matching recolors of the same ID. This
        // prevents one recolored duplicate from taking another organ's metadata.
        // Prefer retained organs when indistinguishable occurrences were filtered out.
        var matchingOrder = entries.OrderBy(entry => entry.Removable).ToArray();
        MatchLegacyBodyEntries(matchingOrder, legacy, used, exactColors: true);
        MatchLegacyBodyEntries(matchingOrder, legacy, used, exactColors: false);

        var additions = _marking.ConvertMarkings(legacy.Where((_, index) => !used[index]).ToList(), species);
        foreach (var (organ, layers) in additions)
        foreach (var (layer, markings) in layers)
        foreach (var marking in markings)
        {
            var index = FindLegacyBodyOccurrence(marking, legacy, used, exactColors: true);
            used[index] = true;
            entries.Add(new LegacyBodyEntry(organ, layer, marking, removable: true)
            {
                Existing = false, LegacyIndex = index,
            });
        }

        foreach (var group in entries.GroupBy(entry => (entry.Organ, entry.Layer)))
        {
            var ordered = new Queue<Marking>(group.Where(entry => entry.LegacyIndex >= 0)
                .OrderBy(entry => entry.LegacyIndex).Select(entry => entry.Value));
            var result = new List<Marking>();
            foreach (var previous in group.Where(entry => entry.Existing))
            {
                if (previous.LegacyIndex < 0 && !previous.Removable)
                    result.Add(previous.Value);
                else if (ordered.TryDequeue(out var next))
                    result.Add(next);
            }
            result.AddRange(ordered);
            if (!organs.TryGetValue(group.Key.Organ, out var layers))
                organs[group.Key.Organ] = layers = new();
            layers[group.Key.Layer] = result;
        }
    }

    private static void MatchLegacyBodyEntries(LegacyBodyEntry[] entries, List<Marking> legacy, bool[] used, bool exactColors)
    {
        foreach (var entry in entries)
        {
            if (entry.LegacyIndex >= 0)
                continue;
            var index = FindLegacyBodyOccurrence(entry.Value, legacy, used, exactColors);
            if (index < 0)
                continue;
            used[index] = true;
            entry.LegacyIndex = index;
            entry.Value = new Marking(entry.Value.MarkingId, legacy[index].MarkingColors)
            {
                IsChildMarking = entry.Value.IsChildMarking,
                Forced = entry.Value.Forced,
            };
        }
    }

    private static int FindLegacyBodyOccurrence(Marking marking, List<Marking> legacy, bool[] used, bool exactColors)
    {
        for (var index = 0; index < legacy.Count; index++)
        {
            if (!used[index] && legacy[index].MarkingId == marking.MarkingId
                && (!exactColors || legacy[index].MarkingColors.SequenceEqual(marking.MarkingColors)))
                return index;
        }
        return -1;
    }

    private sealed class LegacyBodyEntry(ProtoId<OrganCategoryPrototype> organ, HumanoidVisualLayers layer,
        Marking value, bool removable)
    {
        public readonly ProtoId<OrganCategoryPrototype> Organ = organ;
        public readonly HumanoidVisualLayers Layer = layer;
        public readonly bool Removable = removable;
        public Marking Value = value;
        public bool Existing = true;
        public int LegacyIndex = -1;
    }
}
// Arcane-End
