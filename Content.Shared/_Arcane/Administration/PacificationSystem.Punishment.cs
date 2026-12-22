namespace Content.Shared.CombatMode.Pacification;

public sealed partial class PacificationSystem
{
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
