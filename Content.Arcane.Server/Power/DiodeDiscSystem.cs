using Content.Arcane.Shared.Power;
using Content.Shared.ActionBlocker;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Singularity.Components;
using Content.Trauma.Shared.Construction;

namespace Content.Arcane.Server.Power;

public sealed partial class DiodeDiscSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DiodeDiscComponent, AfterInteractEvent>(OnInteract);
        SubscribeLocalEvent<DiodeDiscComponent, DiodeDiscDoAfterEvent>(OnComplete);
    }

    private void OnInteract(Entity<DiodeDiscComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;
        if (!HasComp<EmitterComponent>(target))
            return;
        args.Handled = true;
        if (!CanUpgrade(ent, target, args.User))
            return;
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.Delay,
            new DiodeDiscDoAfterEvent(), ent, target, ent));
    }

    private bool CanUpgrade(Entity<DiodeDiscComponent> ent, EntityUid target, EntityUid user)
        => !TerminatingOrDeleted(ent) && !EntityManager.IsQueuedForDeletion(ent)
           && !TerminatingOrDeleted(target) && !EntityManager.IsQueuedForDeletion(target)
           && !TerminatingOrDeleted(user) && !EntityManager.IsQueuedForDeletion(user)
           && HasComp<EmitterComponent>(target) && !HasComp<UpgradedMachineComponent>(target)
           && ent.Comp.ComponentsToAdd.ContainsKey("UpgradedMachine")
           && ProtoMan.TryIndex(ent.Comp.NewBolt, out var bolt) && !bolt.Abstract
           && _hands.IsHolding(user, ent.Owner) && _blocker.CanInteract(user, target)
           && _interaction.InRangeAndAccessible(user, target);

    private void OnComplete(Entity<DiodeDiscComponent> ent, ref DiodeDiscDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target || args.Used != ent.Owner)
            return;
        args.Handled = true;
        if (!CanUpgrade(ent, target, args.User) || !TryComp<EmitterComponent>(target, out var emitter))
            return;

        EntityManager.AddComponents(target, ent.Comp.ComponentsToAdd, removeExisting: false);
        if (!HasComp<UpgradedMachineComponent>(target))
            return;
        emitter.BoltType = ent.Comp.NewBolt;
        Dirty(target, emitter);
        QueueDel(ent);
    }
}
