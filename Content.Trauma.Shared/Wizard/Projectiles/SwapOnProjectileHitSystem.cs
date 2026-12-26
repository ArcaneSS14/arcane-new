// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Projectiles;
using Content.Shared.Whitelist;

namespace Content.Trauma.Shared.Wizard.Projectiles;

public sealed partial class SwapOnProjectileHitSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedSpellsSystem _spells = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SwapOnProjectileHitComponent, ProjectileHitEvent>(OnHit);
    }

    private void OnHit(Entity<SwapOnProjectileHitComponent> ent, ref ProjectileHitEvent args)
    {
        var (uid, comp) = ent;

        if (args.Shooter == null || args.Shooter.Value == args.Target || TerminatingOrDeleted(uid))
            return;

        if (!_whitelist.IsValid(comp.Whitelist, args.Target))
            return;

        var swapped = _spells.Swap(args.Shooter.Value, // Arcane-Edit
            Transform(args.Shooter.Value),
            args.Target,
            Transform(args.Target),
            comp.Sound,
            comp.Effect);

        if (swapped && comp.DeleteProjectileOnSwap) // Arcane-Edit: delete only after a successful swap
            Del(uid);
    }
}
