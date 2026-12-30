using Content.Server.Movement.Components;
using Content.Server.Movement.Systems;
using Content.Shared.Camera;
using Content.Shared.Hands;
using Content.Shared.Movement.Components;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Content.Shared.Hands.EntitySystems; // Arcane

namespace Content.Server.Wieldable;

public sealed partial class WieldableSystem : SharedWieldableSystem
{
    [Dependency] private ContentEyeSystem _eye = default!;
    [Dependency] private SharedHandsSystem _hands = default!; // Arcane

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CursorOffsetRequiresWieldComponent, ItemUnwieldedEvent>(OnEyeOffsetUnwielded);
        SubscribeLocalEvent<CursorOffsetRequiresWieldComponent, ItemWieldedEvent>(OnEyeOffsetWielded);
        SubscribeLocalEvent<CursorOffsetRequiresWieldComponent, HeldRelayedEvent<GetEyePvsScaleRelayedEvent>>(OnGetEyePvsScale);
        SubscribeLocalEvent<CursorOffsetRequiresWieldComponent, WieldedCursorScopeChangedEvent>(OnScopeAvailabilityChanged); // Arcane
    }

    // Arcane-Start
    private void OnScopeAvailabilityChanged(Entity<CursorOffsetRequiresWieldComponent> ent, ref WieldedCursorScopeChangedEvent args)
    {
        if (TryComp<WieldableComponent>(ent, out var wieldable) && wieldable.Wielded &&
            _hands.IsHeld(ent.Owner, out var user))
            _eye.UpdatePvsScale(user.Value);
    }
    // Arcane-End

    private void OnEyeOffsetUnwielded(Entity<CursorOffsetRequiresWieldComponent> entity, ref ItemUnwieldedEvent args)
    {
        _eye.UpdatePvsScale(args.User);
    }

    private void OnEyeOffsetWielded(Entity<CursorOffsetRequiresWieldComponent> entity, ref ItemWieldedEvent args)
    {
        _eye.UpdatePvsScale(args.User);
    }

    private void OnGetEyePvsScale(Entity<CursorOffsetRequiresWieldComponent> entity,
        ref HeldRelayedEvent<GetEyePvsScaleRelayedEvent> args)
    {
        if (!TryComp(entity, out EyeCursorOffsetComponent? eyeCursorOffset) || !IsWieldedCursorScopeActive(entity)) // Arcane-Edit: Wielded > shared scope conditions
            return;

        args.Args.Scale += eyeCursorOffset.PvsIncrease;
    }
}
