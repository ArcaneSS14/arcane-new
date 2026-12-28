using Content.Goobstation.Common.Body;
using Content.Shared.Body;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Trauma.Shared.Silicon.Components;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Body.Organs;

/// <summary>
/// Moves an IPC's mind into its positronic brain on removal and into an empty host on insertion or recruitment.
/// Borg chassis slots are handled separately by SharedBorgSystem.
/// </summary>
public sealed partial class IpcBrainMindSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMindSystem _minds = default!;

    private static readonly ProtoId<OrganCategoryPrototype> IpcBrainCategory = "IPCBrain";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BorgBrainComponent, OrganGotRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<BorgBrainComponent, OrganGotInsertedEvent>(OnInserted);
        SubscribeLocalEvent<OrganComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<PendingIpcMindTransferEvent>(OnPendingMindTransfer);
    }

    private void OnRemoved(Entity<BorgBrainComponent> brain, ref OrganGotRemovedEvent args)
    {
        if (args.Organ.Category != IpcBrainCategory || !HasComp<SiliconComponent>(args.Target))
            return;

        var check = new BeforeBrainRemovedEvent();
        RaiseLocalEvent(args.Target, ref check);
        if (!check.Blocked)
            TransferOwner(args.Target, brain);
    }

    private void OnInserted(Entity<BorgBrainComponent> brain, ref OrganGotInsertedEvent args)
    {
        if (args.Organ.Category != IpcBrainCategory)
            return;

        TransferToHost(brain, args.Target);
    }

    private void OnMindAdded(Entity<OrganComponent> brain, ref MindAddedMessage args)
    {
        if (!TryGetInstalledHost(brain, out _))
            return;

        // Finish the original mind transfer and ghost role callbacks before moving the new owner again.
        QueueLocalEvent(new PendingIpcMindTransferEvent(brain, args.Mind.Owner));
    }

    private void OnPendingMindTransfer(PendingIpcMindTransferEvent args)
    {
        // Surgery, deletion or a different mind may have changed the brain while the event was queued.
        if (!TryGetInstalledHost(args.Brain, out var host) || _minds.GetMind(args.Brain) != args.Mind)
            return;

        TransferToHost(args.Brain, host);
    }

    private bool TryGetInstalledHost(EntityUid brain, out EntityUid host)
    {
        host = default;
        if (TerminatingOrDeleted(brain)
            || !HasComp<BorgBrainComponent>(brain)
            || !TryComp<OrganComponent>(brain, out var organ) || organ.Category != IpcBrainCategory
            || !_containers.TryGetContainingContainer(brain, out var container)
            || container.ID != BodyComponent.ContainerID
            || !HasComp<BodyComponent>(container.Owner) || !HasComp<SiliconComponent>(container.Owner)
            || TerminatingOrDeleted(container.Owner))
            return false;

        host = container.Owner;
        return true;
    }

    private void TransferToHost(EntityUid brain, EntityUid host)
    {
        if (TerminatingOrDeleted(host) || !HasComp<SiliconComponent>(host))
            return;

        var check = new BeforeBrainAddedEvent();
        RaiseLocalEvent(host, ref check);
        if (!check.Blocked)
            TransferOwner(brain, host);
    }

    private void TransferOwner(EntityUid from, EntityUid to)
    {
        // Never take a visiting mind or evict another occupant.
        if (TerminatingOrDeleted(from) || TerminatingOrDeleted(to)
            || _minds.GetMind(from) is not { } mind || _minds.GetMind(to) != null
            || HasComp<VisitingMindComponent>(to) || HasComp<ActorComponent>(to))
            return;

        _minds.TransferTo(mind, to);
    }

    private sealed class PendingIpcMindTransferEvent(EntityUid brain, EntityUid mind) : EntityEventArgs
    {
        public EntityUid Brain { get; } = brain;
        public EntityUid Mind { get; } = mind;
    }
}
