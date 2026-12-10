using System.Linq;

namespace Content.Arcane.Client.Chat.RpBinder;

public sealed partial class RpBinderController
{
    internal bool TrySetRememberDepartments(bool remember)
    {
        var data = Data;
        var previous = data.RememberDepartments;
        var selection = data.VisibleDepartments;
        data.RememberDepartments = remember;
        // An unset selection adopts the normal defaults on next open.
        data.VisibleDepartments = remember && _window is { HasCustomVisibility: true } window
            ? window.VisibleScopes.Order(StringComparer.Ordinal).ToList()
            : null;
        if (Storage.Save(data))
            return true;
        data.RememberDepartments = previous;
        data.VisibleDepartments = selection;
        return false;
    }

    internal bool SaveVisibility(IEnumerable<string>? scopes, IEnumerable<string> knownScopes)
    {
        if (!Data.RememberDepartments)
            return true;

        var previous = Data.VisibleDepartments;
        var next = MergeVisibility(scopes, knownScopes, previous);
        if (next is { Count: > RpBinderData.MaxDepartments })
            return false;
        Data.VisibleDepartments = next;
        if (Storage.Save(Data))
            return true;
        Data.VisibleDepartments = previous;
        return false;
    }

    /// <summary>
    /// Keeps choices from other builds unless the player explicitly restores defaults.
    /// </summary>
    internal static List<string>? MergeVisibility(IEnumerable<string>? scopes, IEnumerable<string> knownScopes,
        IEnumerable<string>? previous)
    {
        if (scopes == null)
            return null;

        var known = knownScopes.ToHashSet(StringComparer.Ordinal);
        return scopes.Union(previous?.Where(id => !known.Contains(id)) ?? [], StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToList();
    }

    internal bool ApplyImported(RpBinderData data)
    {
        if (!Storage.Save(data))
            return false;

        Cancel(false);
        _data = data;
        _bindsDirty = true;
        _window?.ReloadLibrary();
        return true;
    }
}
