using Content.Shared.Preferences.Loadouts;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    private void RestoreImportedLoadouts(IPrototypeManager prototypes)
    {
        foreach (var (roleId, loadout) in _loadouts)
        {
            if (!prototypes.TryIndex<RoleLoadoutPrototype>(roleId, out var role))
                continue;

            RestoreImportedLoadoutGroup(loadout, role, prototypes, "Trinkets", "AssistiveItems");
            RestoreImportedLoadoutGroup(loadout, role, prototypes, "MedicalEyewear", "Glasses");
            if (roleId == "JobRoboticist")
            {
                RestoreImportedLoadoutGroup(loadout, role, prototypes, "ScientistEnvirogloves", "RoboticistEnvirogloves");
                RestoreImportedLoadoutGroup(loadout, role, prototypes, "ScientistEnvirohelm", "RoboticistEnvirohelm");
                RestoreImportedLoadoutGroup(loadout, role, prototypes, "ScientistEnvirosuit", "RoboticistEnvirosuit");
            }

            foreach (var (groupId, items) in loadout.SelectedLoadouts)
            {
                if (items.Count < 2 || groupId.Id == "Inventory" || !prototypes.TryIndex(groupId, out var group)
                    || group.MaxLimit <= 0 || items.Count <= group.MaxLimit)
                    continue;

                items.RemoveAll(item => !group.Loadouts.Contains(item.Prototype) || !prototypes.HasIndex(item.Prototype));
            }
        }
    }

    private static void RestoreImportedLoadoutGroup(RoleLoadout loadout, RoleLoadoutPrototype role,
        IPrototypeManager prototypes, ProtoId<LoadoutGroupPrototype> from, ProtoId<LoadoutGroupPrototype> to)
    {
        var choices = loadout.SelectedLoadouts;
        if (!choices.TryGetValue(from, out var oldChoices) || choices.ContainsKey(to)
            || !role.Groups.Contains(to) || !prototypes.TryIndex(to, out var target))
            return;

        var source = role.Groups.Contains(from) && prototypes.TryIndex(from, out var existingSource) ? existingSource : null;
        Loadout? selected = null;
        foreach (var choice in oldChoices)
        {
            if (source?.Loadouts.Contains(choice.Prototype) == true
                || !target.Loadouts.Contains(choice.Prototype) || !prototypes.HasIndex(choice.Prototype))
                continue;
            if (selected != null && !selected.Equals(choice))
                return;
            selected = choice;
        }

        if (selected != null)
            choices.Add(to, new List<Loadout> { selected });
    }
}
