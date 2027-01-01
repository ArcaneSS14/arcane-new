using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Popups;

namespace Content.Shared.Actions;

public sealed partial class DangerousActionSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private PacificationSystem _pacification = default!; // Arcane-Edit: EntityQuery<PacifiedComponent> > PacificationSystem

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DangerousActionComponent, ActionAttemptEvent>(OnAttempt);
    }

    private void OnAttempt(Entity<DangerousActionComponent> ent, ref ActionAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (!_pacification.IsPacified(args.User)) // Arcane-Edit: !_pacifiedQuery.HasComp(args.User) > !_pacification.IsPacified(args.User)
            return;

        _popup.PopupEntity(Loc.GetString(ent.Comp.PacificationMessage), args.User, args.User);
        args.Cancelled = true;
    }

}
