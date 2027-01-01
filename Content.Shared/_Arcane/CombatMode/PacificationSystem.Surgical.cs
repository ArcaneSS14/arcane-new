using Content.Shared.Alert;
using Content.Shared.Interaction.Events;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;

namespace Content.Shared.CombatMode.Pacification;

public sealed partial class PacificationSystem
{
    private static readonly ProtoId<AlertPrototype> SurgicalPacificationAlert = "Pacified";

    /// <summary>
    /// Whether either ordinary pacification or a modified brain restricts the entity.
    /// </summary>
    public bool IsPacified(EntityUid uid)
        => HasComp<PacifiedComponent>(uid) || IsSurgicallyPacified(uid);

    private bool IsSurgicallyPacified(EntityUid uid)
        => TryComp<SurgicalPacificationComponent>(uid, out var comp) && !comp.Suspended;

    /// <summary>
    /// Temporarily suppresses the current modified brain's effect without creating or replacing it.
    /// </summary>
    public void SetSurgicalPacificationSuspended(EntityUid uid, bool suspended)
    {
        if (!TryComp<SurgicalPacificationComponent>(uid, out var comp) || comp.Suspended == suspended)
            return;

        comp.Suspended = suspended;
        Dirty(uid, comp);
        if (suspended)
            ClearSurgicalAlert(uid);
        else if (HasComp<CombatModeComponent>(uid))
            _alertsSystem.ShowAlert(uid, SurgicalPacificationAlert);
    }

    private void OnSurgicalStartup(Entity<SurgicalPacificationComponent> ent, ref ComponentStartup args)
    {
        if (!ent.Comp.Suspended && HasComp<CombatModeComponent>(ent))
            _alertsSystem.ShowAlert(ent.Owner, SurgicalPacificationAlert);
    }

    private void OnSurgicalShutdown(Entity<SurgicalPacificationComponent> ent, ref ComponentShutdown args)
        => ClearSurgicalAlert(ent.Owner);

    private void ClearSurgicalAlert(EntityUid uid)
    {
        if (!TryComp<PacifiedComponent>(uid, out var regular) || regular.PacifiedAlert != SurgicalPacificationAlert)
            _alertsSystem.ClearAlert(uid, SurgicalPacificationAlert);
    }

    private void OnSurgicalAttackAttempt(EntityUid uid, SurgicalPacificationComponent component, AttackAttemptEvent args)
    {
        if (!component.Suspended && !HasComp<PacifiedComponent>(uid))
            BlockAttack(uid, ref component.LastAttackedEntity, ref component.NextPopupTime, PacifiedComponent.DefaultPopupCooldown, args);
    }

    private void OnSurgicalShootAttempt(Entity<SurgicalPacificationComponent> ent, ref ShotAttemptedEvent args)
    {
        if (!ent.Comp.Suspended && !HasComp<PacifiedComponent>(ent))
            BlockShot(ent.Owner, ref ent.Comp.LastAttackedEntity, ref ent.Comp.NextPopupTime, PacifiedComponent.DefaultPopupCooldown, ref args);
    }

    private void OnSurgicalThrowAttempt(Entity<SurgicalPacificationComponent> ent, ref BeforeThrowEvent args)
    {
        if (!ent.Comp.Suspended && !HasComp<PacifiedComponent>(ent))
            BlockThrow(ent.Owner, ref args);
    }
}
