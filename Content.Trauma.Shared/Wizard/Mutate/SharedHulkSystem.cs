// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Cargo;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Events;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Slippery;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee.Events;
using Content.Trauma.Common.Cuffs;
using Content.Trauma.Common.Knockdown;
using Content.Trauma.Common.Wizard;
using Content.Trauma.Shared.MartialArts;
using Content.Shared.Cuffs.Components; // Arcane

namespace Content.Trauma.Shared.Wizard.Mutate;

public abstract partial class SharedHulkSystem : EntitySystem
{
    [Dependency] private SharedCuffableSystem _cuffs = default!;

    public static readonly EntProtoId StatusEffectStunned = "StatusEffectStunned";
    public static readonly ProtoId<DamageTypePrototype> Structural = "Structural";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt"; // Arcane

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HulkComponent, BeforeStaminaDamageEvent>(OnBeforeStaminaDamage);
        SubscribeLocalEvent<HulkComponent, GetStaminaResistanceMultiplierEvent>(OnGetStaminaResistanceMultiplier); // Arcane
        SubscribeLocalEvent<HulkComponent, BeforeStatusEffectAddedEvent>(OnBeforeStatusEffect);
        SubscribeLocalEvent<HulkComponent, KnockDownAttemptEvent>(OnKnockDownAttempt);
        SubscribeLocalEvent<HulkComponent, SlipAttemptEvent>(OnSlipAttempt);
        SubscribeLocalEvent<HulkComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<HulkComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<HulkComponent, InstantUncuffEvent>(OnUncuff);
        SubscribeLocalEvent<HulkComponent, EnsnareBrokenEvent>(OnEnsnareBreak);
        SubscribeLocalEvent<HulkComponent, EnsnareModifyFreeDurationEvent>(OnEnsnareModifyDuration);
        SubscribeLocalEvent<HulkComponent, KnockdownOnCollideAttemptEvent>(OnKnockDownAttempt);
        // Arcane-Start
        SubscribeLocalEvent<HulkComponent, ModifyUncuffDurationEvent>(OnModifyUncuffDuration);
        SubscribeLocalEvent<HulkComponent, GetMeleeAttackRateEvent>(OnGetMeleeAttackRate);
        SubscribeLocalEvent<HulkComponent, PhysicalShoveAttemptEvent>(OnPhysicalShoveAttempt);
        // Arcane-End
    }

    private void OnStartup(Entity<HulkComponent> ent, ref ComponentStartup args)
    {
        UpdateColorStartup(ent);
        ent.Comp.StructuralDamage ??= new DamageSpecifier(ProtoMan.Index(Structural), 80f);
    }

    private void OnMeleeHit(Entity<HulkComponent> ent, ref MeleeHitEvent args)
    {
        // Arcane-Edit-Start
        if (ent.Comp.FlatFistDamage > 0f)
        {
            args.BonusDamage += new DamageSpecifier(ProtoMan.Index(Blunt), ent.Comp.FlatFistDamage);
        }
        else
        {
            args.BonusDamage += args.BaseDamage * ent.Comp.FistDamageMultiplier;
            var total = args.BonusDamage.GetTotal();
            if (total > 0 && total > ent.Comp.MaxBonusFistDamage)
                args.BonusDamage *= ent.Comp.MaxBonusFistDamage / total;
        }
        // Arcane-Edit-End

        if (ent.Comp.StructuralDamage != null)
            args.BonusDamage += ent.Comp.StructuralDamage;

        if (args.HitEntities.Count > 0)
            Roar(ent, 0.2f);
    }

    // Arcane-Start
    private void OnGetMeleeAttackRate(Entity<HulkComponent> ent, ref GetMeleeAttackRateEvent args)
    {
        if (args.Weapon == args.User && args.Context == MeleeAttackRateContext.Strike)
            args.Multipliers *= ent.Comp.FistAttackRateMultiplier;
    }

    private void OnPhysicalShoveAttempt(Entity<HulkComponent> ent, ref PhysicalShoveAttemptEvent args)
    {
        args.Cancelled |= ent.Comp.PhysicalShoveImmune;
    }
    // Arcane-End

    [SubscribeLocalEvent]
    private void OnComboAttempt(Entity<HulkComponent> ent, ref ComboAttemptEvent args)
    {
        args.Cancelled |= ent.Comp.MartialsBlocked;
    }

    private void OnSlipAttempt(Entity<HulkComponent> ent, ref SlipAttemptEvent args)
    {
        args.NoSlip |= ent.Comp.SlipImmune; // Arcane-Edit: true > configured immunity
    }

    private void OnBeforeStatusEffect(Entity<HulkComponent> ent, ref BeforeStatusEffectAddedEvent args)
    {
        if (args.Effect != StatusEffectStunned)
            return;

        Roar(ent);
        args.Cancelled = true;
    }

    private void OnKnockDownAttempt(Entity<HulkComponent> ent, ref KnockDownAttemptEvent args)
    {
        // Arcane-Start
        if (!ent.Comp.KnockdownImmune)
            return;
        // Arcane-End
        Roar(ent);
        args.Cancelled = true;
    }

    // Arcane-Start
    private static void OnGetStaminaResistanceMultiplier(Entity<HulkComponent> ent, ref GetStaminaResistanceMultiplierEvent args)
    {
        args.Multiplier = 0f;
    }
    // Arcane-End

    private void OnBeforeStaminaDamage(Entity<HulkComponent> ent, ref BeforeStaminaDamageEvent args)
    {
        args.Cancelled = true;
    }

    // Arcane-Start
    private void OnModifyUncuffDuration(Entity<HulkComponent> ent, ref ModifyUncuffDurationEvent args)
    {
        if (args.User == args.Target && ent.Comp.BreakoutDurationMultiplier > 0f)
            args.Duration *= ent.Comp.BreakoutDurationMultiplier;
    }
    // Arcane-End

    private void OnUncuff(Entity<HulkComponent> ent, ref InstantUncuffEvent args)
    {
        Roar(ent);
        // Arcane-Start
        if (ent.Comp.BreakoutDurationMultiplier > 0f)
            return;
        // Arcane-End
        _cuffs.Uncuff(args.Target, ent, args.Cuff);
    }

    private void OnEnsnareBreak(Entity<HulkComponent> ent, ref EnsnareBrokenEvent args)
    {
        if (ent.Owner == args.Target)
            Roar(ent);
    }

    private void OnEnsnareModifyDuration(Entity<HulkComponent> ent, ref EnsnareModifyFreeDurationEvent args)
    {
        if (ent.Owner == args.Target)
            args.FreeTime *= ent.Comp.BreakoutDurationMultiplier; // Arcane-Edit: 0 > configured multiplier
    }

    private void OnKnockDownAttempt(Entity<HulkComponent> ent, ref KnockdownOnCollideAttemptEvent args)
    {
        // Arcane-Start
        if (!ent.Comp.KnockdownImmune)
            return;
        // Arcane-End
        Roar(ent);
        args.Cancelled = true;
    }

    protected virtual void UpdateColorStartup(Entity<HulkComponent> hulk)
    {
    }

    public virtual void Roar(Entity<HulkComponent> hulk, float prob = 1f)
    {
    }
}
