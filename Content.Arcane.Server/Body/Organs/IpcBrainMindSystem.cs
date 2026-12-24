using Content.Goobstation.Common.Body;
using Content.Shared.Body;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Trauma.Shared.Silicon.Components;
using Robust.Shared.Player;

namespace Content.Arcane.Server.Body.Organs;

/// <summary>
/// Moves an IPC's mind into its positronic brain on removal and back into an empty host on insertion.
/// Borg chassis slots are handled separately by SharedBorgSystem.
/// </summary>
public sealed partial class IpcBrainMindSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _minds = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BorgBrainComponent, OrganGotRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<BorgBrainComponent, OrganGotInsertedEvent>(OnInserted);
    }

    private void OnRemoved(Entity<BorgBrainComponent> brain, ref OrganGotRemovedEvent args)
    {
        if (args.Organ.Category != "IPCBrain" || !HasComp<SiliconComponent>(args.Target))
            return;

        var check = new BeforeBrainRemovedEvent();
        RaiseLocalEvent(args.Target, ref check);
        if (!check.Blocked)
            TransferOwner(args.Target, brain);
    }

    private void OnInserted(Entity<BorgBrainComponent> brain, ref OrganGotInsertedEvent args)
    {
        if (args.Organ.Category != "IPCBrain" || !HasComp<SiliconComponent>(args.Target))
            return;

        var check = new BeforeBrainAddedEvent();
        RaiseLocalEvent(args.Target, ref check);
        if (!check.Blocked)
            TransferOwner(brain, args.Target);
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
}
