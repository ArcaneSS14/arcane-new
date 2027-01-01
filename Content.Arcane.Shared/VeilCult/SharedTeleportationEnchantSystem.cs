using Content.Shared.Veil.Cult.Components;
using Content.Shared.UserInterface;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.Prototypes;
using EnchantedComponent = Content.Shared.Veil.Cult.Components.VeilCultEnchantedComponent;

namespace Content.Shared.Veil.Cult;

public abstract partial class SharedTeleportationEnchantSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedDoAfterSystem _doAfterSystem = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    private static readonly EntProtoId TeleportEffect = "EffectTeleportationShort";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TeleportationEnchantComponent, TeleportEnchantDestinationMessage>(OnTeleportToLocationRequest);
        SubscribeLocalEvent<VeilCultistComponent, VeilCultTeleportDoAfterEvent>(OnTeleportSuccess);
    }

    private void OnTeleportToLocationRequest(Entity<TeleportationEnchantComponent> ent, ref TeleportEnchantDestinationMessage args)
    {
        if (!HasComp<VeilCultistComponent>(args.Actor) ||
            !_interaction.InRangeUnobstructed(args.Actor, ent.Owner))
            return;

        if (!TryGetEntity(args.NetEnt, out var telePointEnt) || TerminatingOrDeleted(telePointEnt) || !HasComp<VeilCultBeaconComponent>(telePointEnt))
            return;

        Teleport(args.Actor, args.NetEnt, ent.Owner);
        _ui.CloseUis(ent.Owner);
    }

    private void Teleport(EntityUid user, NetEntity beacon, EntityUid used)
    {
        var doAfterEventArgs = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(4),
            new VeilCultTeleportDoAfterEvent() { Beacon = beacon },
            eventTarget: user,
            used: used
            )
        {
            BreakOnMove = false,
            BreakOnDamage = true,
            NeedHand = true
        };

        _doAfterSystem.TryStartDoAfter(doAfterEventArgs);
    }

    private void OnTeleportSuccess(EntityUid uid, VeilCultistComponent comp, VeilCultTeleportDoAfterEvent args)
    {
        if (args.Used == null || args.Cancelled || args.Handled ||
            TerminatingOrDeleted(args.Used.Value) ||
            !TryGetEntity(args.Beacon, out var beacon) ||
            beacon is not { } beaconUid ||
            TerminatingOrDeleted(beaconUid) ||
            !HasComp<VeilCultBeaconComponent>(beaconUid) ||
            !HasComp<VeilCultistComponent>(uid) ||
            !_hands.IsHolding(uid, args.Used.Value) ||
            !_interaction.InRangeUnobstructed(uid, args.Used.Value) ||
            !_interaction.InRangeUnobstructed(uid, beaconUid))
            return;

        Spawn(TeleportEffect, Transform(uid).Coordinates);
        _transform.SetCoordinates(uid, Transform(beaconUid).Coordinates);

        RemComp<EnchantedComponent>(args.Used.Value);
        RemComp<TeleportationEnchantComponent>(args.Used.Value);
        RemComp<ActivatableUIComponent>(args.Used.Value);
        args.Handled = true;
    }
}
