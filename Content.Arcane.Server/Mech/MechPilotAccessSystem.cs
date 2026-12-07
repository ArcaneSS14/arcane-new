using Content.Server.Mech.Systems;
using Content.Server.Popups;
using Content.Shared.Access.Systems;
using Content.Shared.Mech.EntitySystems;

namespace Content.Arcane.Server.Mech;

public sealed partial class MechPilotAccessSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private PopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MechPilotAccessComponent, MechEntryEvent>(OnEntry, before: [typeof(MechSystem)]);
    }

    private void OnEntry(EntityUid uid, MechPilotAccessComponent component, MechEntryEvent args)
    {
        if (args.Handled || args.Cancelled || _access.IsAllowed(args.User, uid))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("mech-pilot-access-denied"), uid, args.User);
    }
}
