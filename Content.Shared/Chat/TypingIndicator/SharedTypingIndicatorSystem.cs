// using Content.Shared.ActionBlocker; // Arcane-Edit: Validation is server-owned
using Content.Shared.Clothing;
using Content.Shared.Inventory;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared.Chat.TypingIndicator;

/// <summary>
///     Supports typing indicators on entities.
/// </summary>
public abstract partial class SharedTypingIndicatorSystem : EntitySystem
{
    /* // Arcane-Edit-Start: Move raw permission validation to the server system.
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    */ // Arcane-Edit-End
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>
    ///     Default ID of <see cref="TypingIndicatorPrototype"/>
    /// </summary>
    public static readonly ProtoId<TypingIndicatorPrototype> InitialIndicatorId = "default";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<TypingIndicatorComponent, PlayerDetachedEvent>(OnPlayerDetached);

        SubscribeLocalEvent<TypingIndicatorClothingComponent, ClothingGotEquippedEvent>(OnGotEquipped);
        SubscribeLocalEvent<TypingIndicatorClothingComponent, ClothingGotUnequippedEvent>(OnGotUnequipped);
        SubscribeLocalEvent<TypingIndicatorClothingComponent, InventoryRelayedEvent<BeforeShowTypingIndicatorEvent>>(BeforeShow);

        // SubscribeAllEvent<TypingChangedEvent>(OnTypingChanged); // Arcane-Edit: Validation is server-owned
    }

    private void OnPlayerAttached(PlayerAttachedEvent ev)
    {
        // when player poses entity we want to make sure that there is typing indicator
        EnsureComp<TypingIndicatorComponent>(ev.Entity);
        // we also need appearance component to sync visual state
        EnsureComp<AppearanceComponent>(ev.Entity);
    }

    protected virtual void OnPlayerDetached(EntityUid uid, TypingIndicatorComponent component, PlayerDetachedEvent args) // Arcane-Edit: Permit server cleanup
    {
        // player left entity body - hide typing indicator
        SetTypingIndicatorState(uid, TypingIndicatorState.None);
    }

    private void OnGotEquipped(Entity<TypingIndicatorClothingComponent> entity, ref ClothingGotEquippedEvent args)
    {
        entity.Comp.GotEquippedTime = _timing.CurTime;
        // Arcane-Start
        var refresh = new TypingIndicatorRefreshEvent();
        RaiseLocalEvent(args.Wearer, ref refresh);
        // Arcane-End
    }

    private void OnGotUnequipped(Entity<TypingIndicatorClothingComponent> entity, ref ClothingGotUnequippedEvent args)
    {
        entity.Comp.GotEquippedTime = null;
        // Arcane-Start
        var refresh = new TypingIndicatorRefreshEvent();
        RaiseLocalEvent(args.Wearer, ref refresh);
        // Arcane-End
    }

    private void BeforeShow(Entity<TypingIndicatorClothingComponent> entity, ref InventoryRelayedEvent<BeforeShowTypingIndicatorEvent> args)
    {
        args.Args.TryUpdateTimeAndIndicator(entity.Comp.TypingIndicatorPrototype, entity.Comp.GotEquippedTime);
    }

    // Arcane-Start
    /// <summary>
    /// Returns the validated outgoing speech state for an existing relay.
    /// </summary>
    public TypingIndicatorState GetSpeechRelayState(EntityUid source)
        => TryComp<TypingIndicatorComponent>(source, out var typing) ? typing.SpeechRelay : TypingIndicatorState.None;
    // Arcane-End

    // Arcane-Edit-Start: Only validated server state can select an indicator or be relayed.
    protected void SetTypingIndicatorState(EntityUid uid, TypingIndicatorState state, string indicator = "")
    {
        if (!TryComp<AppearanceComponent>(uid, out var appearance))
            return;

        _appearance.SetData(uid, TypingIndicatorVisuals.State, state, appearance);
        _appearance.SetData(uid, TypingIndicatorVisuals.Indicator, indicator, appearance);
    }
    // Arcane-Edit-End
}
