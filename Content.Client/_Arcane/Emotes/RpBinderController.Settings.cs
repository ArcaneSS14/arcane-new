using System.Linq;

namespace Content.Client._Arcane.Emotes;

public sealed partial class RpBinderController
{
    internal bool TrySetRememberDepartments(bool remember)
    {
        var data = Data;
        var previous = data.RememberDepartments;
        var selection = data.VisibleDepartments;
        data.RememberDepartments = remember;
        // An unset selection adopts the normal defaults on next open.
        data.VisibleDepartments = remember ? _window?.VisibleScopes.Order(StringComparer.Ordinal).ToList() : null;
        if (Storage.Save(data))
            return true;
        data.RememberDepartments = previous;
        data.VisibleDepartments = selection;
        return false;
    }

    internal bool SaveVisibility(IEnumerable<string> scopes)
    {
        if (!Data.RememberDepartments)
            return true;

        var previous = Data.VisibleDepartments;
        Data.VisibleDepartments = scopes.Order(StringComparer.Ordinal).ToList();
        if (Storage.Save(Data))
            return true;
        Data.VisibleDepartments = previous;
        return false;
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
