using Content.Arcane.Common.Antagonists;
using Content.Goobstation.Shared.Changeling.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Medical.Common.Targeting;
using Content.Shared.Damage.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Antagonists;

public sealed partial class ChangelingCocoonSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly EntProtoId Cocoon = "ChangelingCocoon";
    private static readonly ProtoId<DamageTypePrototype> DrainDamage = "Cellular";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AbsorbableComponent, PreserveAbsorptionVictimEvent>(OnDrain);
    }

    private void OnDrain(Entity<AbsorbableComponent> ent, ref PreserveAbsorptionVictimEvent args)
    {
        if (args.Handled || HasComp<ChangelingDrainedComponent>(ent))
            return;

        // Failure to enclose the body must not restore irreversible absorption.
        EnsureComp<ChangelingDrainedComponent>(ent);
        _damage.TryChangeDamage(ent.Owner, new DamageSpecifier(_prototypes.Index(DrainDamage), 100),
            true, false, targetPart: TargetBodyPart.All);
        args.Handled = true;

        var cocoon = Spawn(Cocoon, _transform.GetMoverCoordinates(ent));
        var container = _containers.EnsureContainer<ContainerSlot>(cocoon, "cocoon");
        if (!_containers.Insert(ent.Owner, container))
            QueueDel(cocoon);
    }
}
