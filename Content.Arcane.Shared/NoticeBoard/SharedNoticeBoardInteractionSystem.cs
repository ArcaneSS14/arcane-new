using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;

namespace Content.Arcane.Shared.NoticeBoard;

public sealed partial class SharedNoticeBoardInteractionSystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<UserInterfaceUserComponent, InRangeOverrideEvent>(OnCheckRange);
    }

    private void OnCheckRange(Entity<UserInterfaceUserComponent> actor, ref InRangeOverrideEvent args)
    {
        if (args.Handled || !HasComp<PaperComponent>(args.Target) ||
            !_storage.TryGetContainingStorage(args.Target, out var storage) ||
            !HasComp<NoticeBoardComponent>(storage.Value.Owner) ||
            !_ui.IsUiOpen(storage.Value.Owner, StorageComponent.StorageUiKey.Key, actor))
            return;

        // A pinned sheet has the board's position, but no wall-mount exemption of its own.
        // Check the mount's actual accessibility and approach angle, not just its distance.
        args.InRange = _interaction.InRangeAndAccessible(actor.Owner, storage.Value.Owner, args.Range);
        args.Handled = true;
    }
}
