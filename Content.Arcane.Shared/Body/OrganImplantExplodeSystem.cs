using Content.Shared.Body;
using Content.Shared.Explosion.EntitySystems;
using Content.Shared.Whitelist;

namespace Content.Arcane.Shared.Body;

public sealed partial class OrganImplantExplodeSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedExplosionSystem _explosion = default!;

    [SubscribeLocalEvent]
    private void OnImplanted(Entity<OrganImplantExplodeComponent> ent, ref OrganGotInsertedEvent args)
    {
        if (!_net.IsServer || ent.Comp.Detonated ||
            (_whitelist.IsWhitelistPassOrNull(ent.Comp.Whitelist, args.Target) &&
             !_whitelist.IsWhitelistPass(ent.Comp.Blacklist, args.Target)))
            return;

        ent.Comp.Detonated = true;
        _explosion.QueueExplosion(args.Target, ent.Comp.ExplosionPrototype.Id,
            ent.Comp.TotalIntensity, ent.Comp.Slope, ent.Comp.MaxTileIntensity);
        QueueDel(ent);
    }
}
