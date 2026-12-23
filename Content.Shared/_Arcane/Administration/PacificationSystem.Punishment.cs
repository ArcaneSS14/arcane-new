using Content.Shared._Arcane.Administration;

namespace Content.Shared.CombatMode.Pacification;

public sealed partial class PacificationSystem
{
    /// <summary>
    /// Keeps independent Pax pacification and hands subsequent component cleanup to its status owner.
    /// </summary>
    public bool TryPreserveIndependentPacification(EntityUid uid)
    {
        // Pax still applies the legacy GenericStatusEffect key; query its owner until that effect is migrated.
#pragma warning disable CS0618
        var effects = EntityManager.System<Content.Shared.StatusEffect.StatusEffectsSystem>();
        return effects.TryAdoptStatusComponent<PacifiedComponent>(uid, "Pacified");
#pragma warning restore CS0618
    }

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
