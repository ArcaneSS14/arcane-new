// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Weapons.Melee.Events;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Weapons;
using Content.Trauma.Shared.Knowledge.Components;
using Content.Trauma.Shared.MartialArts.Components;
// Arcane-Start
using Content.Shared.Damage.Prototypes;
using Content.Trauma.Shared.Weapons.Classes;
// Arcane-End

namespace Content.Trauma.Shared.Knowledge.Systems;

public sealed partial class MeleeKnowledgeSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;

    // Arcane-Start
    [Dependency] private WeaponClassSystem _classes = default!;
    private static readonly EntProtoId MeleeWeapon = "MeleeWeaponKnowledge";
    private static readonly EntProtoId Unarmed = "MeleeKnowledge";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    // Arcane-End

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<KnowledgeHolderComponent, GetUserMeleeDamageEvent>(OnGetUserDamage); // Arcane-Edit: relay only > common skill before martial art effects
    }

    // Arcane-Start
    private void OnGetUserDamage(Entity<KnowledgeHolderComponent> ent, ref GetUserMeleeDamageEvent args)
    {
        if (_knowledge.SkillsEnabled && _knowledge.GetContainer(ent) is { } brain)
        {
            if (_classes.IsUnarmed(ent, args.Weapon))
            {
                var bonus = _knowledge.GetKnowledge(brain, Unarmed)?.Comp.NetLevel ?? 0;
                if (bonus > 0)
                    args.Damage.DamageDict[Blunt] = args.Damage.DamageDict.GetValueOrDefault(Blunt) + bonus;
            }
            else
            {
                var level = _knowledge.GetKnowledge(brain, MeleeWeapon)?.Comp.NetLevel ?? 0;
                args.Damage *= SkillProgression.Effect(level);
            }
        }

        _knowledge.RelayActiveEvent(ent, ref args);
    }
    // Arcane-End

    [SubscribeLocalEvent]
    private void OnGetMeleeAttackRate(Entity<MeleeSpeedKnowledgeComponent> ent, ref GetMeleeAttackRateEvent args)
    {
        if (args.Weapon != args.User)
            return; // don't speed up actual weapons just punches

        var level = _knowledge.GetLevel(ent.Owner);
        args.Multipliers *= ent.Comp.Curve.GetCurve(level);
    }

    [SubscribeLocalEvent]
    private void OnGetMeleeDamage(Entity<MeleeDamageKnowledgeComponent> ent, ref GetUserMeleeDamageEvent args)
    {
        var level = _knowledge.GetLevel(ent.Owner);
        args.Damage *= ent.Comp.Curve.GetCurve(level);
    }
}
