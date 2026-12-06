using Content.Arcane.Shared.Teleportation;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;

namespace Content.Arcane.Server.Teleportation;

/// <summary>
///     This is a drop-in replacement for the upstream <c>ScramOnTriggerSystem</c> that only teleports to
///     a free, non-space tile on the same grid the user is standing on, at least <see cref="MinTeleportDistance"/>
///     tiles away. It also handles users that are buckled or stuffed into a container (e.g. a locker).
///     Uniformly random spots are sampled in the teleport range until one satisfies every condition;
///     candidates that fail the conditions are skipped.
///
///     The action event is only marked handled on a successful teleport, so the action does not spend a
///     charge or start a cooldown when no valid destination can be found.
/// </summary>
public sealed partial class ScramImplantSystem : SharedScramImplantSystem
{
    private const float MinTeleportDistance = 20f;
    private const float MaxTeleportDistance = 200f;

    /// <summary>
    ///     How many random candidate locations are sampled before giving up. Keeps the search bounded so a
    ///     destination is not spun up forever on a grid with no valid tile.
    /// </summary>
    private const int TeleportAttempts = 10;

    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private IRobustRandom _random = default!;

    protected override bool TryEscapeTeleport(EntityUid user, SoundSpecifier teleportSound)
        => TryEscapeTeleport(user, teleportSound, exhaustiveSearch: false);

    /// <summary>
    /// Finds a destination even if random sampling misses, when used as a fallback for a ritual.
    /// </summary>
    public bool TryEscapeTeleport(EntityUid user, SoundSpecifier teleportSound, bool exhaustiveSearch)
    {
        // No teleport when the user is in space (no grid underneath), and no free-tile check without a body.
        var gridUid = Transform(user).GridUid;
        if (gridUid is not { } uid || !TryComp<PhysicsComponent>(user, out var physics)
            || !TryComp<MapGridComponent>(uid, out var grid))
            return false;

        // Find a valid destination first so a failed search has no side effects (and spends no charge).
        var userWorldPos = _transform.GetWorldPosition(user);
        var collisionMask = (CollisionGroup) physics.CollisionMask;
        if (exhaustiveSearch)
            collisionMask |= CollisionGroup.MobMask;

        // Sample uniformly random spots in the teleport range until one satisfies every condition: on the
        // same grid, not space, not blocked. Candidates that fail the conditions are skipped; if no
        // candidate fits after <see cref="TeleportAttempts"/> tries the teleport is cancelled so the
        // action is not spent.
        EntityCoordinates? targetCoords = null;
        for (var i = 0; i < TeleportAttempts; i++)
        {
            var distance = MinTeleportDistance + (MaxTeleportDistance - MinTeleportDistance) * _random.NextFloat();
            var candidateWorldPos = userWorldPos + _random.NextAngle().ToVec() * distance;

            var tileIndices = _map.WorldToTile(uid, grid, candidateWorldPos);

            if (!_map.TryGetTileRef(uid, grid, tileIndices, out var tileRef))
                continue;

            // Never teleport into open space or into a blocked tile.
            if (_turf.IsSpace(tileRef) || _turf.IsTileBlocked(tileRef, collisionMask))
                continue;

            targetCoords = _turf.GetTileCenter(tileRef);
            break;
        }

        if (targetCoords == null && exhaustiveSearch)
            targetCoords = FindFallbackDestination(uid, grid, userWorldPos, collisionMask);

        if (targetCoords is not { } coords)
            return false;

        if (TryComp<BuckleComponent>(user, out var buckle) && buckle.Buckled)
        {
            if (exhaustiveSearch)
                _buckle.Unbuckle((user, buckle), null);
            else if (!_buckle.TryUnbuckle(user, null, buckle, false))
                return false;
        }

        if (TryComp<PullableComponent>(user, out var pull) && _pulling.IsPulled(user, pull))
            _pulling.TryStopPull(user, pull, ignoreGrab: true);

        if (TryComp<PullerComponent>(user, out var puller) && TryComp<PullableComponent>(puller.Pulling, out var pullable))
            _pulling.TryStopPull(puller.Pulling.Value, pullable, ignoreGrab: true);

        if (_container.TryGetContainingContainer(user, out var container))
        {
            // Yank the user out of a locker/container in one step, placing them at the destination.
            if (!_container.Remove((user, Transform(user), MetaData(user)), container, force: true, destination: coords))
                return false;
        }
        else
        {
            _transform.SetCoordinates(user, coords);
        }

        // A single arrival sound at the destination, only once the user has actually been teleported.
        _audio.PlayPvs(teleportSound, coords);
        return true;
    }

    private EntityCoordinates? FindFallbackDestination(EntityUid uid, MapGridComponent grid,
        System.Numerics.Vector2 origin, CollisionGroup collisionMask)
    {
        EntityCoordinates? preferred = null;
        EntityCoordinates? alternative = null;
        var preferredCount = 0;
        var alternativeCount = 0;

        var originTile = _map.WorldToTile(uid, grid, origin);
        foreach (var tile in _map.GetAllTiles(uid, grid))
        {
            if (tile.GridIndices == originTile || _turf.IsSpace(tile) || _turf.IsTileBlocked(tile, collisionMask))
                continue;

            var coords = _turf.GetTileCenter(tile);
            var distance = System.Numerics.Vector2.DistanceSquared(origin, _transform.ToWorldPosition(coords));

            // Prefer the implant's normal range, but use a different free tile on smaller grids.
            if (distance is >= MinTeleportDistance * MinTeleportDistance and <= MaxTeleportDistance * MaxTeleportDistance)
            {
                if (_random.Next(++preferredCount) == 0)
                    preferred = coords;
            }
            else if (_random.Next(++alternativeCount) == 0)
                alternative = coords;
        }

        return preferred ?? alternative;
    }
}
