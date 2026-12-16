using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Trauma.Common.Paper;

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
        SubscribeLocalEvent<PaperComponent, PaperMutationAttemptEvent>(OnPaperMutationAttempt);
        SubscribeLocalEvent<PaperComponent, SignAttemptEvent>(OnPaperSignAttempt);
    }

    /// <summary>
    /// Checks whether a sheet is currently attached to a notice board, not just displayed in one.
    /// </summary>
    public bool IsPinned(EntityUid paper)
        => _storage.TryGetContainingStorage(paper, out var storage) && HasComp<NoticeBoardComponent>(storage.Value.Owner);

    /// <summary>
    /// Applies a paper's vision requirement to its preview for the actual viewer.
    /// </summary>
    public bool CanShowPreview(EntityUid? viewer, EntityUid paper)
        => viewer is { } actor &&
            (!HasComp<ActivatableUIRequiresVisionComponent>(paper) ||
                !TryComp<BlindableComponent>(actor, out var eyes) || !eyes.IsBlind);

    private void OnPaperMutationAttempt(Entity<PaperComponent> paper, ref PaperMutationAttemptEvent args)
    {
        if (IsPinned(paper))
            args.Cancelled = true;
    }

    private void OnPaperSignAttempt(Entity<PaperComponent> paper, ref SignAttemptEvent args)
    {
        if (IsPinned(paper))
            args.Cancelled = true;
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
