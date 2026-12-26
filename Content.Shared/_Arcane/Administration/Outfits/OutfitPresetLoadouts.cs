using System.Linq;
using Content.Shared.Clothing;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._Arcane.Administration.Outfits;

/// <summary>Resolves the same standard preset layers for the editor preview, validation and issuance.</summary>
public static class OutfitPresetLoadouts
{
    /// <summary>Returns jobs using this preset in stable precedence order.</summary>
    public static IEnumerable<JobPrototype> GetJobs(StartingGearPrototype preset, IPrototypeManager prototypes)
        => prototypes.EnumeratePrototypes<JobPrototype>()
            .Where(job => job.StartingGear == preset.ID)
            .OrderBy(job => job.ID, StringComparer.Ordinal);

    /// <summary>Resolves each matching job's standard role loadout without using private player preferences.</summary>
    public static IEnumerable<(RoleLoadout Loadout, RoleLoadoutPrototype Role)> GetRoles(StartingGearPrototype preset,
        HumanoidCharacterProfile profile, IPrototypeManager prototypes)
    {
        foreach (var job in GetJobs(preset, prototypes))
        {
            if (!prototypes.TryIndex<RoleLoadoutPrototype>(LoadoutSystem.GetJobPrototype(job.ID), out var role))
                continue;

            var loadout = new RoleLoadout(role.ID);
            loadout.SetDefault(profile, null, prototypes);
            yield return (loadout, role);
        }
    }

    /// <summary>Returns the base gear, then standard role options in job and group order. Later layers override equipment slots.</summary>
    public static IEnumerable<IEquipmentLoadout> GetLayers(StartingGearPrototype preset, HumanoidCharacterProfile profile,
        IPrototypeManager prototypes)
    {
        yield return preset;
        foreach (var (loadout, role) in GetRoles(preset, profile, prototypes))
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
