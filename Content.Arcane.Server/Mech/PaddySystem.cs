using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Arcane.Shared.Mech;
using Content.Server.Interaction;
using Content.Server.Mech.Systems;
using Content.Server.Popups;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Mech;

public sealed partial class PaddySystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private InteractionSystem _interaction = default!;
    [Dependency] private MechSystem _mechs = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<PaddyMechComponent, MechEntryEvent>(OnEntry, before: [typeof(MechSystem)]);
        SubscribeLocalEvent<PaddyMechComponent, EntRemovedFromContainerMessage>(OnMechContainerRemoved);
        SubscribeLocalEvent<PaddyMechComponent, EntityTerminatingEvent>(OnMechTerminating);
        SubscribeLocalEvent<PaddyMechComponent, GetVerbsEvent<AlternativeVerb>>(OnReleaseVerb);
        SubscribeLocalEvent<PaddyMechComponent, MoveEvent>(OnMove);

        SubscribeLocalEvent<PaddyClawComponent, ComponentStartup>(OnClawStartup);
        SubscribeLocalEvent<PaddyClawComponent, AfterInteractEvent>(OnClawInstallAttempt, before: [typeof(MechEquipmentSystem)]);
        SubscribeLocalEvent<PaddyClawComponent, InsertEquipmentEvent>(OnClawInstallFinish, before: [typeof(MechEquipmentSystem)]);
        SubscribeLocalEvent<PaddyClawComponent, UserActivateInWorldEvent>(OnClawActivate);
        SubscribeLocalEvent<PaddyClawComponent, PaddyCaptureEvent>(OnCapture);
        SubscribeLocalEvent<PaddyClawComponent, ContainerRelayMovementEntityEvent>(OnResist);
        SubscribeLocalEvent<PaddyClawComponent, PaddyBreakoutEvent>(OnBreakout);
        SubscribeLocalEvent<PaddyClawComponent, MechEquipmentUiStateReadyEvent>(OnUiState);
        SubscribeLocalEvent<PaddyClawComponent, MechEquipmentUiMessageRelayEvent>(OnUiMessage);
        SubscribeLocalEvent<PaddyClawComponent, MechEquipmentRemovedEvent>(OnClawRemoved);
        SubscribeLocalEvent<PaddyClawComponent, EntityTerminatingEvent>(OnClawTerminating);
        SubscribeLocalEvent<PaddyClawComponent, EntRemovedFromContainerMessage>(OnClawContainerRemoved);

        SubscribeLocalEvent<PaddyConversionKitComponent, AfterInteractEvent>(OnUseKit, before: [typeof(MechEquipmentSystem)]);
        SubscribeLocalEvent<PaddyConversionKitComponent, PaddyConversionEvent>(OnConvert);
    }

    private void OnEntry(Entity<PaddyMechComponent> ent, ref MechEntryEvent args)
    {
        if (args.Handled || args.Cancelled || _access.IsAllowed(args.User, ent))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("paddy-entry-access-denied"), ent, args.User);
    }

    private void OnClawStartup(Entity<PaddyClawComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.HoldingCell = _containers.EnsureContainer<Container>(ent, "paddy-cell");
    }

    private void OnClawInstallAttempt(Entity<PaddyClawComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Target is { } target && TryComp<MechComponent>(target, out var mech) && !CanInstallClaw(target, mech))
            args.Handled = true;
    }

    private void OnClawInstallFinish(Entity<PaddyClawComponent> ent, ref InsertEquipmentEvent args)
    {
        if (args.Args.Target is { } target && TryComp<MechComponent>(target, out var mech) && !CanInstallClaw(target, mech))
            args.Handled = true;
    }

    private bool CanInstallClaw(EntityUid target, MechComponent mech)
        => HasComp<PaddyMechComponent>(target) && !mech.EquipmentContainer.ContainedEntities.Any(uid => HasComp<PaddyClawComponent>(uid));

    private void OnClawActivate(Entity<PaddyClawComponent> ent, ref UserActivateInWorldEvent args)
    {
        if (args.Handled || ent.Comp.Capture != null ||
            !CanCapture(ent, args.User, args.Target, out _))
            return;

        var capture = new DoAfterArgs(EntityManager, args.User, ent.Comp.CaptureTime, new PaddyCaptureEvent(),
            ent, target: args.Target, used: ent)
        {
            BreakOnMove = true,
            MultiplyDelay = false,
        };

        if (!_doAfter.TryStartDoAfter(capture, out ent.Comp.Capture))
        {
            ent.Comp.Capture = null;
            return;
        }

        args.Handled = true;
        _audio.PlayPvs(ent.Comp.CaptureSound, args.User);
    }

    private void OnCapture(Entity<PaddyClawComponent> ent, ref PaddyCaptureEvent args)
    {
        ent.Comp.Capture = null;
        if (args.Handled || args.Cancelled || args.Args.Target is not { } target ||
            !CanCapture(ent, args.User, target, out var mech) ||
            !_mechs.TryChangeEnergy(args.User, -ent.Comp.CaptureEnergy, mech))
            return;

        args.Handled = true;
        if (!_containers.Insert(target, ent.Comp.HoldingCell))
            _mechs.TryChangeEnergy(args.User, ent.Comp.CaptureEnergy, mech);

        _mechs.UpdateUserInterface(args.User, mech);
    }

    private bool CanCapture(Entity<PaddyClawComponent> claw, EntityUid mech, EntityUid target, [NotNullWhen(true)] out MechComponent? comp)
    {
        comp = null;
        if (!TryGetHost(claw, out var host) || host.Owner != mech)
            return false;

        comp = host.Comp;
        return comp.CurrentSelectedEquipment == claw.Owner &&
            !comp.Broken &&
            comp.PilotSlot.ContainedEntity is { } pilot && _mobs.IsAlive(pilot) &&
            _actionBlocker.CanComplexInteract(pilot) &&
            target != mech && target != pilot &&
            comp.Energy >= claw.Comp.CaptureEnergy &&
            claw.Comp.HoldingCell.ContainedEntities.Count < claw.Comp.Capacity &&
            HasComp<HumanoidProfileComponent>(target) &&
            HasComp<MobStateComponent>(target) && !_mobs.IsDead(target) &&
            !TerminatingOrDeleted(target) && !Transform(target).Anchored &&
            !_containers.IsEntityInContainer(target) &&
            _interaction.InRangeUnobstructed(mech, target);
    }

    private void OnResist(Entity<PaddyClawComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (ent.Comp.Breakout != null || !ent.Comp.HoldingCell.Contains(args.Entity) ||
            !_actionBlocker.CanMove(args.Entity) || !TryGetHost(ent, out var mech))
            return;

        var breakout = new DoAfterArgs(EntityManager, args.Entity, ent.Comp.BreakoutTime, new PaddyBreakoutEvent(),
            ent, target: mech)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DistanceThreshold = null,
            MultiplyDelay = false,
        };

        if (!_doAfter.TryStartDoAfter(breakout, out ent.Comp.Breakout))
        {
            ent.Comp.Breakout = null;
            return;
        }

        _popup.PopupEntity(Loc.GetString("paddy-breakout-start"), args.Entity, args.Entity);
    }

    private void OnBreakout(Entity<PaddyClawComponent> ent, ref PaddyBreakoutEvent args)
    {
        ent.Comp.Breakout = null;
        if (args.Handled || args.Cancelled || !ent.Comp.HoldingCell.Contains(args.User) ||
            !TryGetHost(ent, out var mech))
            return;

        args.Handled = true;
        ReleaseAll(ent, mech);
    }

    private void OnMove(Entity<PaddyMechComponent> ent, ref MoveEvent args)
    {
        if (args.OldPosition == args.NewPosition || !TryComp<MechComponent>(ent, out var mech))
            return;

        foreach (var equipment in mech.EquipmentContainer.ContainedEntities)
        {
            if (TryComp<PaddyClawComponent>(equipment, out var claw) && claw.Breakout is { } breakout)
                _doAfter.Cancel(breakout);
        }
    }

    private void OnUiState(Entity<PaddyClawComponent> ent, ref MechEquipmentUiStateReadyEvent args)
    {
        args.States.Add(GetNetEntity(ent), new MechGrabberUiState
        {
            Contents = GetNetEntityList(ent.Comp.HoldingCell.ContainedEntities.ToList()),
            MaxContents = ent.Comp.Capacity,
        });
    }

    private void OnUiMessage(Entity<PaddyClawComponent> ent, ref MechEquipmentUiMessageRelayEvent args)
    {
        if (args.Message is not MechGrabberEjectMessage msg ||
            !TryGetHost(ent, out var mech) || mech.Comp.PilotSlot.ContainedEntity != msg.Actor ||
            !TryGetEntity(msg.Item, out var target) || !ent.Comp.HoldingCell.Contains(target.Value))
            return;

        Release(ent, mech, target.Value);
    }

    private void OnReleaseVerb(Entity<PaddyMechComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !_access.IsAllowed(args.User, ent) ||
            !TryComp<MechComponent>(ent, out var mech) ||
            !mech.EquipmentContainer.ContainedEntities.Any(equipment =>
                TryComp<PaddyClawComponent>(equipment, out var claw) && claw.HoldingCell.ContainedEntities.Count > 0))
            return;

        var actor = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("paddy-release-detainees"),
            Act = () =>
            {
                if (_access.IsAllowed(actor, ent) && _interaction.InRangeUnobstructed(actor, ent.Owner))
                    ReleaseFromMech(ent, mech);
            },
        });
    }

    private void OnMechContainerRemoved(Entity<PaddyMechComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (TryComp<MechComponent>(ent, out var mech) && args.Container == mech.PilotSlot)
            ReleaseFromMech(ent, mech);
    }

    private void OnMechTerminating(Entity<PaddyMechComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TryComp<MechComponent>(ent, out var mech))
            ReleaseFromMech(ent, mech);
    }

    private void OnClawRemoved(Entity<PaddyClawComponent> ent, ref MechEquipmentRemovedEvent args)
        => ReleaseAll(ent, args.Mech);

    private void OnClawTerminating(Entity<PaddyClawComponent> ent, ref EntityTerminatingEvent args)
        => ReleaseAll(ent, TryGetHost(ent, out var mech) ? mech.Owner : ent.Owner);

    private void OnClawContainerRemoved(Entity<PaddyClawComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container != ent.Comp.HoldingCell)
            return;

        if (ent.Comp.Breakout is { } breakout && breakout.Uid == args.Entity)
            _doAfter.Cancel(breakout);

        if (TryGetHost(ent, out var mech) && !TerminatingOrDeleted(mech))
            _mechs.UpdateUserInterface(mech, mech);
    }

    private void ReleaseFromMech(EntityUid uid, MechComponent mech)
    {
        foreach (var equipment in mech.EquipmentContainer.ContainedEntities)
        {
            if (TryComp<PaddyClawComponent>(equipment, out var claw))
                ReleaseAll((equipment, claw), uid);
        }
    }

    private void ReleaseAll(Entity<PaddyClawComponent> ent, EntityUid source)
    {
        _doAfter.Cancel(ent.Comp.Capture);
        _doAfter.Cancel(ent.Comp.Breakout);
        foreach (var target in ent.Comp.HoldingCell.ContainedEntities.ToArray())
            Release(ent, source, target);
    }

    private void Release(Entity<PaddyClawComponent> claw, EntityUid source, EntityUid target)
    {
        // The hull's current position is safer than projecting through adjacent walls.
        if (!TerminatingOrDeleted(target))
            _containers.Remove(target, claw.Comp.HoldingCell, force: true, destination: _transform.GetMoverCoordinates(source));
    }

    private bool TryGetHost(EntityUid claw, out Entity<MechComponent> mech)
    {
        mech = default;
        if (!TryComp<MechEquipmentComponent>(claw, out var equipment) ||
            equipment.EquipmentOwner is not { } owner ||
            !HasComp<PaddyMechComponent>(owner) ||
            !TryComp<MechComponent>(owner, out var comp) ||
            !comp.EquipmentContainer.Contains(claw))
            return false;

        mech = (owner, comp);
        return true;
    }

    private void OnUseKit(Entity<PaddyConversionKitComponent> kit, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target ||
            MetaData(target).EntityPrototype is not { } proto || !kit.Comp.Sources.Contains(proto.ID))
            return;

        args.Handled = true;
        if (!CanConvert(target, out _))
        {
            _popup.PopupEntity(Loc.GetString("paddy-conversion-chassis-not-ready"), target, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, kit.Comp.ConversionTime,
            new PaddyConversionEvent(), kit, target: target, used: kit)
        {
            NeedHand = true,
            BreakOnMove = true,
        });
    }

    private void OnConvert(Entity<PaddyConversionKitComponent> kit, ref PaddyConversionEvent args)
    {
        if (args.Handled || args.Cancelled || EntityManager.IsQueuedForDeletion(kit) ||
            args.Args.Target is not { } target || MetaData(target).EntityPrototype is not { } proto || !kit.Comp.Sources.Contains(proto.ID) ||
            !CanConvert(target, out var source))
            return;

        var xform = Transform(target);
        var replacement = Spawn(kit.Comp.Result, xform.Coordinates);
        _transform.SetLocalRotation(replacement, xform.LocalRotation);
        if (source.BatterySlot.ContainedEntity is { } battery)
        {
            if (!_containers.Remove(battery, source.BatterySlot))
            {
                QueueDel(replacement);
                return;
            }

            var replacementMech = Comp<MechComponent>(replacement);
            _mechs.InsertBattery(replacement, battery, replacementMech);
            if (!replacementMech.BatterySlot.Contains(battery))
            {
                _mechs.InsertBattery(target, battery, source);
                QueueDel(replacement);
                return;
            }
        }

        args.Handled = true;
        QueueDel(target);
        QueueDel(kit);
    }

    private bool CanConvert(EntityUid source, [NotNullWhen(true)] out MechComponent? mech)
    {
        return TryComp(source, out mech) && !mech.Broken && mech.Integrity == mech.MaxIntegrity &&
            mech.PilotSlot.ContainedEntity == null && mech.EquipmentContainer.ContainedEntities.Count == 0 &&
            !_containers.IsEntityInContainer(source) && !TerminatingOrDeleted(source) &&
            !EntityManager.IsQueuedForDeletion(source);
    }
}
