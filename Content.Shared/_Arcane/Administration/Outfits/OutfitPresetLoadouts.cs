using System.Linq;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._Arcane.Administration.Outfits;

/// <summary>
/// Resolves the same preset layers for the editor preview, validation and issuance.
/// </summary>
public static class OutfitPresetLoadouts
{
    /// <summary>Returns jobs using this preset in stable precedence order.</summary>
    public static IEnumerable<JobPrototype> GetJobs(StartingGearPrototype preset, IPrototypeManager prototypes)
        => prototypes.EnumeratePrototypes<JobPrototype>()
            .Where(job => job.StartingGear == preset.ID)
            .OrderBy(job => job.ID, StringComparer.Ordinal);

    /// <summary>
    /// Returns the last wearable item for each slot across the already resolved layers.
    /// </summary>
    public static Dictionary<string, EntProtoId> GetEquipment(IEnumerable<IEquipmentLoadout> layers)
    {
        var equipment = new Dictionary<string, EntProtoId>(StringComparer.Ordinal);
        foreach (var layer in layers)
        {
            foreach (var (slot, item) in layer.Equipment)
                equipment[slot.Id] = item;
        }
        return equipment;
    }

    /// <summary>
    /// Base gear first, then the selected role options in job and group order.
    /// </summary>
    public static IEnumerable<IEquipmentLoadout> GetLayers(StartingGearPrototype preset,
        IEnumerable<(RoleLoadout Loadout, RoleLoadoutPrototype Role)> roles, IPrototypeManager prototypes)
    {
        yield return preset;
        foreach (var (loadout, role) in roles)
        {
            foreach (var group in role.Groups)
            {
                if (!loadout.SelectedLoadouts.TryGetValue(group, out var selected))
                    continue;

                foreach (var option in selected)
                {
                    if (!prototypes.TryIndex(option.Prototype, out var item))
                        continue;

                    if (prototypes.TryIndex(item.StartingGear, out var gear))
                        yield return gear;

                    yield return item;
                }
            }
        }
    }
}
