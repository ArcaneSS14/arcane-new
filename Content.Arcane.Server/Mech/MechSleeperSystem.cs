using System.Linq;
using Content.Arcane.Shared.Mech;
using Content.Medical.Common.Targeting;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Interaction;
using Content.Server.Mech.Systems;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Mech;

public sealed partial class MechSleeperSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private InteractionSystem _interaction = default!;
    [Dependency] private MechSystem _mechs = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private RespiratorSystem _respirator = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MechSleeperComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<MechSleeperComponent, UserActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<MechSleeperComponent, MechSleeperLoadEvent>(OnLoad);
        SubscribeLocalEvent<MechSleeperComponent, ContainerRelayMovementEntityEvent>(OnPatientMove);
        SubscribeLocalEvent<MechSleeperComponent, MechEquipmentUiStateReadyEvent>(OnUiState);
        SubscribeLocalEvent<MechSleeperComponent, MechEquipmentUiMessageRelayEvent>(OnUiMessage);
        SubscribeLocalEvent<MechSleeperComponent, MechEquipmentRemovedEvent>(OnEquipmentRemoved);
        SubscribeLocalEvent<MechSleeperComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<MechSleeperComponent, EntRemovedFromContainerMessage>(OnPatientRemoved);
        SubscribeLocalEvent<MechSleeperComponent, EntGotRemovedFromContainerMessage>(OnModuleRemoved);
        SubscribeLocalEvent<MechSleeperHostComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<MechSleeperComponent, ContainerGettingInsertedAttemptEvent>(OnMountAttempt);
    }

    private void OnStartup(Entity<MechSleeperComponent> ent, ref ComponentStartup args)
        => ent.Comp.Patient = _containers.EnsureContainer<ContainerSlot>(ent, "patient");

    private void OnActivate(Entity<MechSleeperComponent> ent, ref UserActivateInWorldEvent args)
    {
        if (args.Handled || !TryGetHost(ent, out var mech) || mech.Owner != args.User ||
            !CanLoad(ent, mech, args.Target, voluntary: false))
            return;

        args.Handled = _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.LoadingDelay,
            new MechSleeperLoadEvent(), ent, target: args.Target, used: ent)
        {
            BreakOnMove = true,
            MultiplyDelay = false,
        });
    }

    private void OnLoad(Entity<MechSleeperComponent> ent, ref MechSleeperLoadEvent args)
    {
        if (args.Handled || args.Cancelled || args.Args.Target is not { } patient ||
            !TryGetHost(ent, out var mech) || mech.Owner != args.User || !CanLoad(ent, mech, patient, voluntary: false))
            return;

        args.Handled = Insert(ent, mech, patient);
    }

    private void OnMountAttempt(Entity<MechSleeperComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        var owner = args.Container.Owner;
        if (!TryComp<MechComponent>(owner, out var mech) || args.Container != mech.EquipmentContainer)
            return;

        if (!HasComp<MechSleeperHostComponent>(owner) || !args.AssumeEmpty &&
            mech.EquipmentContainer.ContainedEntities.Any(uid => uid != ent.Owner && HasComp<MechSleeperComponent>(uid)))
            args.Cancel();
    }

    private void OnVerbs(Entity<MechSleeperHostComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !TryComp<MechComponent>(ent, out var mech))
            return;

        var user = args.User;
        foreach (var module in mech.EquipmentContainer.ContainedEntities)
        {
            if (!TryComp<MechSleeperComponent>(module, out var comp))
                continue;

            Entity<MechSleeperComponent> sleeper = (module, comp);
            if (comp.Patient.ContainedEntity is { } patient && _access.IsAllowed(user, ent))
            {
                args.Verbs.Add(new AlternativeVerb
                {
                    Text = Loc.GetString("mech-sleeper-eject"),
                    Act = () =>
                    {
                        if (TryGetHost(sleeper, out var current) && current.Owner == ent.Owner &&
                            _access.IsAllowed(user, ent) && _actionBlocker.CanInteract(user, ent) &&
                            _interaction.InRangeUnobstructed(user, ent.Owner))
                            Release(sleeper, ent, patient);
                    },
                });
            }
            else if (CanLoad(sleeper, (ent.Owner, mech), user, voluntary: true))
            {
                args.Verbs.Add(new AlternativeVerb
                {
                    Text = Loc.GetString("mech-sleeper-enter"),
                    Act = () =>
                    {
                        if (TryGetHost(sleeper, out var current) && current.Owner == ent.Owner &&
                            CanLoad(sleeper, current, user, voluntary: true))
                            Insert(sleeper, current, user);
                    },
                });
            }

            return;
        }
    }

    private bool CanLoad(Entity<MechSleeperComponent> ent, Entity<MechComponent> mech, EntityUid patient, bool voluntary)
    {
        if (ent.Comp.Patient.ContainedEntity != null || mech.Comp.Broken || mech.Comp.Energy < ent.Comp.TreatmentEnergy ||
            mech.Comp.PilotSlot.ContainedEntity is not { } pilot || !_mobs.IsAlive(pilot) || !_actionBlocker.CanComplexInteract(pilot) ||
            patient == pilot || TerminatingOrDeleted(patient) || !HasComp<HumanoidProfileComponent>(patient) ||
            _mobs.IsDead(patient) || Transform(patient).Anchored || _containers.IsEntityInContainer(patient) ||
            TryComp<BuckleComponent>(patient, out var buckle) && buckle.Buckled ||
            TryComp<StrapComponent>(patient, out var strap) && strap.BuckledEntities.Count > 0 ||
            !_interaction.InRangeUnobstructed(mech.Owner, patient))
            return false;

        return voluntary
            ? _mobs.IsAlive(patient) && _actionBlocker.CanInteract(patient, mech)
            : mech.Comp.CurrentSelectedEquipment == ent.Owner && _mobs.IsCritical(patient);
    }

    private bool Insert(Entity<MechSleeperComponent> ent, Entity<MechComponent> mech, EntityUid patient)
    {
        if (!_containers.Insert(patient, ent.Comp.Patient))
            return false;

        ent.Comp.NextTreatment = _timing.CurTime + ent.Comp.TreatmentInterval;
        _mechs.UpdateUserInterface(mech, mech);
        return true;
    }

    private void OnPatientMove(Entity<MechSleeperComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (_actionBlocker.CanMove(args.Entity) && TryGetHost(ent, out var mech))
            Release(ent, mech, args.Entity);
    }

    private void OnUiState(Entity<MechSleeperComponent> ent, ref MechEquipmentUiStateReadyEvent args)
        => args.States.Add(GetNetEntity(ent), new MechGrabberUiState
        {
            Contents = ent.Comp.Patient.ContainedEntity is { } patient ? [GetNetEntity(patient)] : [],
            MaxContents = 1,
        });

    private void OnUiMessage(Entity<MechSleeperComponent> ent, ref MechEquipmentUiMessageRelayEvent args)
    {
        if (args.Message is MechGrabberEjectMessage msg && TryGetHost(ent, out var mech) &&
            mech.Comp.PilotSlot.ContainedEntity == msg.Actor && TryGetEntity(msg.Item, out var patient))
            Release(ent, mech, patient.Value);
    }

    private void OnEquipmentRemoved(Entity<MechSleeperComponent> ent, ref MechEquipmentRemovedEvent args)
        => ReleaseOccupant(ent, args.Mech);

    private void OnModuleRemoved(Entity<MechSleeperComponent> ent, ref EntGotRemovedFromContainerMessage args)
        => ReleaseOccupant(ent, args.Container.Owner);

    private void OnTerminating(Entity<MechSleeperComponent> ent, ref EntityTerminatingEvent args)
        => ReleaseOccupant(ent, TryGetHost(ent, out var mech) ? mech.Owner : ent.Owner);

    private void OnPatientRemoved(Entity<MechSleeperComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container == ent.Comp.Patient && TryGetHost(ent, out var mech) && !TerminatingOrDeleted(mech))
            _mechs.UpdateUserInterface(mech, mech);
    }

    private void ReleaseOccupant(Entity<MechSleeperComponent> ent, EntityUid source)
    {
        if (ent.Comp.Patient?.ContainedEntity is { } patient)
            Release(ent, source, patient);
    }

    private void Release(Entity<MechSleeperComponent> ent, EntityUid source, EntityUid patient)
    {
        if (ent.Comp.Patient.Contains(patient) && !TerminatingOrDeleted(patient))
            _containers.Remove(patient, ent.Comp.Patient, force: true, destination: _transform.GetMoverCoordinates(source));
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MechSleeperComponent>();
        while (query.MoveNext(out var module, out var comp))
        {
            if (comp.Patient.ContainedEntity is not { } patient || now < comp.NextTreatment)
                continue;

            Entity<MechSleeperComponent> sleeper = (module, comp);
            if (!TryGetHost(sleeper, out var mech))
            {
                Release(sleeper, module, patient);
                continue;
            }

            if (mech.Comp.Broken || mech.Comp.PilotSlot.ContainedEntity == null ||
                !_mechs.TryChangeEnergy(mech, -comp.TreatmentEnergy, mech))
            {
                Release(sleeper, mech, patient);
                continue;
            }

            comp.NextTreatment = now + comp.TreatmentInterval;
            // Support treats oxygen loss only when the patient has breathable air; it does not create it.
            if (!_mobs.IsDead(patient) && TryComp<RespiratorComponent>(patient, out var respirator) &&
                TryComp<DamageableComponent>(patient, out var damageable) &&
                _respirator.CanMetabolizeInhaledAir((patient, respirator)))
                _damage.ChangeDamage((patient, damageable), comp.Treatment, ignoreResistances: true, interruptsDoAfters: false,
                    targetPart: TargetBodyPart.Vital);
        }
    }

    private bool TryGetHost(EntityUid module, out Entity<MechComponent> mech)
    {
        if (TryComp<MechEquipmentComponent>(module, out var equipment) && equipment.EquipmentOwner is { } owner &&
            HasComp<MechSleeperHostComponent>(owner) && TryComp<MechComponent>(owner, out var comp) &&
            comp.EquipmentContainer.Contains(module))
        {
            mech = (owner, comp);
            return true;
        }

        mech = default;
        return false;
    }
}
