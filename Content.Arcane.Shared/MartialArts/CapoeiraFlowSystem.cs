using Content.Shared.Standing;
using Content.Trauma.Shared.MartialArts;
using Robust.Shared.Timing;

namespace Content.Arcane.Shared.MartialArts;

/// <summary>
/// Counts the somersaults of <see cref="CapoeiraFlowComponent"/>, clients animate them.
/// </summary>
public sealed partial class CapoeiraFlowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    [SubscribeLocalEvent]
    private void OnComboPerformed(Entity<CapoeiraFlowComponent> ent, ref ComboPerformedEvent args)
    {
        if (_standing.IsDown(args.User))
            return;

        var comp = EnsureComp<CapoeiraFlowUserComponent>(args.User);
        comp.Flips++;
        comp.LastFlip = _timing.CurTime;
        Dirty(args.User, comp);
    }
}
