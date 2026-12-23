using Content.Shared._Arcane.Administration;
using Content.Shared.StatusEffect;
using Robust.Shared.Prototypes;

namespace Content.Shared.CombatMode.Pacification;

public sealed partial class PacificationSystem
{
    private static readonly ProtoId<StatusEffectPrototype> PacifiedStatusEffect = "Pacified";
    // Pax still uses the legacy status owner; remove this dependency when that effect is migrated.
#pragma warning disable CS0618
    [Dependency] private Content.Shared.StatusEffect.StatusEffectsSystem _statusEffects = default!;
#pragma warning restore CS0618

    /// <summary>
    /// Keeps independent Pax pacification and hands subsequent component cleanup to its status owner.
    /// </summary>
    public bool TryPreserveIndependentPacification(EntityUid uid)
    {
        // Pax still applies the legacy GenericStatusEffect key; query its owner until that effect is migrated.
#pragma warning disable CS0618
        if (!_statusEffects.TryAdoptStatusComponent<PacifiedComponent>(uid, PacifiedStatusEffect.Id))
            return false;
#pragma warning restore CS0618
        // The adopted default Pax component did not disable combat/disarm controls itself.
        // Its eventual shutdown must leave controls owned by other effects alone.
        SetExternalCombatOwnership((uid, Comp<PacifiedComponent>(uid)));
        return true;
    }

    /// <summary>
    /// The punishment owner restores combat flags; replicate this before any later Pax adoption/removal.
    /// </summary>
    public void SetExternalCombatOwnership(Entity<PacifiedComponent> ent)
    {
        ent.Comp.PreserveCombatFlagsOnShutdown = true;
        Dirty(ent);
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
