using Content.Shared._Arcane.Administration;

namespace Content.Shared.CombatMode.Pacification;

public sealed partial class PacificationSystem
{
    private void NotifyPunishmentPacifiedShutdown(EntityUid uid)
    {
        if (!TryComp<PunishmentRestrictionComponent>(uid, out var restriction) || !restriction.PacifismRestricted)
            return;

        var ev = new PunishmentPacifiedShutdownEvent();
        RaiseLocalEvent(uid, ref ev);
    }

    /// <summary>
    /// Changes combat restrictions on an existing pacified body through its owning system.
    /// </summary>
    public void SetCombatRestrictions(Entity<PacifiedComponent> ent, bool disallowAllCombat, bool disallowDisarm)
    {
        ent.Comp.DisallowAllCombat = disallowAllCombat;
        ent.Comp.DisallowDisarm = disallowDisarm;
        Dirty(ent);

        if (!TryComp<CombatModeComponent>(ent, out var combat))
            return;

        if (disallowAllCombat)
            _combatSystem.SetInCombatMode(ent, false, combat);
        if (disallowDisarm && combat.CanDisarm != null)
            _combatSystem.SetCanDisarm(ent, false, combat);
        _actionsSystem.SetEnabled(combat.CombatToggleActionEntity, !disallowAllCombat);
    }
}
