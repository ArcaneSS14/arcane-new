// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Weapons.Ranged;
using Content.Shared.Mobs.Systems;
using Content.Shared.Projectiles;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Components;
// Arcane-Start
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Trauma.Common.Knowledge;
// Arcane-End

namespace Content.Trauma.Shared.Knowledge.Systems;

public sealed partial class ShootingKnowledgeSystem : EntitySystem
{
    [Dependency] private SharedKnowledgeSystem _knowledge = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    private static readonly EntProtoId ShootingKnowledge = "ShootingKnowledge";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GunComponent, GunRefreshModifiersEvent>(OnRefreshSkillModifiers); // Arcane-Edit: per-weapon recoil class > one shooting skill

        SubscribeLocalEvent<KnowledgeHolderComponent, AmmoShotUserEvent>(OnAddShootingExperience);
        SubscribeLocalEvent<ProjectileComponent, ProjectileHitEvent>(OnHitShootingExperience);
    }

    // Arcane-Edit-Start: Shape base spread and camera recoil separately from flat, per-shot spread effects.
    private void OnRefreshSkillModifiers(Entity<GunComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (!_knowledge.SkillsEnabled || args.User is not { } user || user == ent.Owner ||
            _knowledge.GetContainer(user) == null)
            return;

        var level = _knowledge.GetKnowledgeLevel(user, ShootingKnowledge);
        var spread = SkillProgression.Delay(level);
        args.MinAngle = new Angle(args.MinAngle.Theta * spread);
        args.MaxAngle = new Angle(args.MaxAngle.Theta * spread);
        args.AngleIncrease = new Angle(args.AngleIncrease.Theta * SkillProgression.Delay(level, 0.05f));
        args.CameraRecoilScalar *= spread;
    }
    // Arcane-Edit-End

    private void OnAddShootingExperience(Entity<KnowledgeHolderComponent> ent, ref AmmoShotUserEvent args)
    {
        // Arcane-Start
        if (!args.FiredHitscan && args.FiredProjectiles.Count == 0)
            return;
        // Arcane-End

        if (_knowledge.GetContainer(ent.Owner) is not { } brain)
            return;
        // TODO: scale it based on the gun, pistols are easier to shoot than railguns
        _knowledge.AddExperience(brain, ShootingKnowledge, 1); // Arcane-Edit: limit 20 > no limit
    }

    private void OnHitShootingExperience(Entity<ProjectileComponent> ent, ref ProjectileHitEvent args)
    {
        if (args.Shooter is not { } shooter || _knowledge.GetContainer(shooter) is not { } brain || !_mobState.IsAlive(args.Target))
            return;

        // TODO: higher caliber has higher limit
        _knowledge.AddExperience(brain, ShootingKnowledge, 1); // Arcane-Edit: limit 10 > no limit
    }
}
