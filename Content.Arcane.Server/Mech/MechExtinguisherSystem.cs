using System.Linq;
using Content.Server.Chemistry.EntitySystems;
using Content.Server.Interaction;
using Content.Server.Mech.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Timing.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;

namespace Content.Arcane.Server.Mech;

[RegisterComponent]
public sealed partial class MechExtinguisherComponent : Component
{
    [DataField]
    public string Solution = "water";

    [DataField]
    public FixedPoint2 AmountPerSpray = FixedPoint2.New(10);
}

public sealed partial class MechExtinguisherSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InteractionSystem _interaction = default!;
    [Dependency] private MechSystem _mechs = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UseDelaySystem _delay = default!;
    [Dependency] private VaporSystem _vapor = default!;

    private const int SprayCount = 8;
    private const float SprayDistance = 2f;
    private const float SpraySpeed = 2f;

    private static readonly EntProtoId SprayPrototype = "ExtinguisherSpray";
    private static readonly EntProtoId RefillTankPrototype = "WaterTank";
    private static readonly ReagentId Water = new("Water", null);
    private static readonly SoundSpecifier SpraySound = new SoundPathSpecifier("/Audio/Effects/extinguish.ogg");
    private static readonly SoundSpecifier RefillSound = new SoundPathSpecifier("/Audio/Effects/refill.ogg");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MechExtinguisherComponent, MechEquipmentUiStateReadyEvent>(OnStateReady);
        SubscribeLocalEvent<MechExtinguisherComponent, MechEquipmentUiMessageRelayEvent>(OnMessage);
    }

    private void OnStateReady(Entity<MechExtinguisherComponent> ent, ref MechEquipmentUiStateReadyEvent args)
    {
        if (_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out _, out var solution))
        {
            args.States.Add(GetNetEntity(ent), new MechExtinguisherUiState(
                solution.Volume, solution.MaxVolume, ent.Comp.AmountPerSpray * SprayCount));
        }
    }

    private void OnMessage(Entity<MechExtinguisherComponent> ent, ref MechEquipmentUiMessageRelayEvent args)
    {
        if (args.Message is not MechExtinguisherUiMessage message ||
            !TryComp<MechEquipmentComponent>(ent, out var equipment) ||
            equipment.EquipmentOwner is not { } host ||
            !TryComp<MechComponent>(host, out var mech) ||
            mech.Broken || mech.Integrity <= 0 ||
            !mech.EquipmentContainer.Contains(ent) ||
            _mechs.GetEquipmentOperator((host, mech)) != message.Actor ||
            !_mobs.IsAlive(message.Actor) || !_actionBlocker.CanComplexInteract(message.Actor) ||
            !_solutions.TryGetSolution(ent.Owner, ent.Comp.Solution, out var receiver, out var solution))
            return;

        var changed = message.Command switch
        {
            MechExtinguisherCommand.Spray => TrySpray(ent, host, message.Actor, receiver.Value),
            MechExtinguisherCommand.Refill => TryRefill(host, message.Actor, receiver.Value, solution.AvailableVolume),
            _ => false,
        };

        if (changed)
            _mechs.UpdateUserInterface(host, mech);
    }

    private bool TrySpray(Entity<MechExtinguisherComponent> ent,
        EntityUid mech, EntityUid pilot, Entity<SolutionComponent> reservoir)
    {
        var perSpray = ent.Comp.AmountPerSpray;
        if (perSpray <= FixedPoint2.Zero ||
            reservoir.Comp.Solution.Volume < perSpray * SprayCount ||
            !_delay.TryResetDelay(ent.Owner, checkDelayed: true))
            return false;

        var origin = _transform.GetMapCoordinates(mech);
        for (var i = 0; i < SprayCount; i++)
        {
            // Start near the chassis center so an adjacent wall still intercepts the spray.
            var direction = new Angle(Math.Tau * i / SprayCount).ToVec();
            var spray = Spawn(SprayPrototype, origin.Offset(direction * 0.1f));
            if (!_vapor.TryAddSolution(spray, reservoir, perSpray))
            {
                QueueDel(spray);
                continue;
            }

            var xform = Transform(spray);
            _transform.SetWorldRotation(xform, direction.ToAngle());
            _vapor.Start(spray, xform, direction * SprayDistance, SpraySpeed,
                origin.Offset(direction * SprayDistance), SprayDistance / SpraySpeed, pilot);
        }

        _audio.PlayPvs(SpraySound, mech);
        return true;
    }

    private bool TryRefill(EntityUid mech, EntityUid pilot, Entity<SolutionComponent> reservoir, FixedPoint2 free)
    {
        if (free <= FixedPoint2.Zero)
            return false;

        var xform = Transform(mech);
        if (xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            // Facing is local to the grid, including when a shuttle is rotated on its map.
            var facing = (_transform.GetWorldRotation(xform) - _transform.GetWorldRotation(gridUid)).GetDir();
            var tileIndex = _map.TileIndicesFor(gridUid, grid, xform.Coordinates) + facing.ToIntVec();
            var tile = _map.GetTileRef(gridUid, grid, tileIndex);

            foreach (var tank in _lookup.GetEntitiesInTile(tile, LookupFlags.Static | LookupFlags.Dynamic))
            {
                if (MetaData(tank).EntityPrototype is not { } prototype ||
                    !ProtoMan.EnumerateParents(prototype, includeSelf: true).Any(proto => proto.ID == RefillTankPrototype.Id) ||
                    Transform(tank).GridUid != gridUid ||
                    _map.TileIndicesFor(gridUid, grid, Transform(tank).Coordinates) != tileIndex ||
                    !_interaction.InRangeUnobstructed(mech, tank, 2f, CollisionGroup.Opaque, overlapCheck: false) ||
                    !_solutions.TryGetSolution(tank, "tank", out var tankEntity, out var solution) ||
                    solution.Volume <= FixedPoint2.Zero || solution.GetReagentQuantity(Water) != solution.Volume)
                    continue;

                var water = _solutions.SplitSolution(tankEntity.Value, FixedPoint2.Min(free, solution.Volume));
                _solutions.TryAddSolution(reservoir, water);
                _audio.PlayPvs(RefillSound, mech);
                return true;
            }
        }

        _popup.PopupEntity(Loc.GetString("arcane-mech-extinguisher-refill-failed"), mech, pilot);
        return false;
    }
}
