using Content.Server.Database;
using Content.Shared.Preferences.Loadouts;

namespace Content.Server.Preferences.Managers;

public sealed partial class ServerPreferencesManager
{
    private void FilterOverflowingStoredLoadouts(ProfileLoadoutGroup stored, List<Loadout> choices)
    {
        if (choices.Count < 2 || stored.GroupName == "Inventory"
            || !_prototypeManager.TryIndex<LoadoutGroupPrototype>(stored.GroupName, out var group)
            || group.MaxLimit <= 0 || choices.Count <= group.MaxLimit)
            return;

        // A missing choice must not consume one of the slots validated by RoleLoadout.
        // Leave the stored rows alone, and let normal validation check every retained choice.
        choices.RemoveAll(choice => !group.Loadouts.Contains(choice.Prototype) || !_prototypeManager.HasIndex(choice.Prototype));
    }
}
