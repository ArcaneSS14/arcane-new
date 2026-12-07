using System.Linq;
using Content.Shared.Ghost.Systems;
using Robust.Shared.Player;

namespace Content.Server.Ghost;

// Arcane-Start
public sealed partial class GhostSystem
{
    private const int MaxLocationWarps = 512;
    private static readonly TimeSpan WarpRequestInterval = TimeSpan.FromMilliseconds(650);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ICommonSession, WarpRequestCooldown> _warpRequests = new();
    private List<GhostWarp> _cachedWarpLocations = new();
    private TimeSpan _refreshWarpLocationsAt;

    private List<GhostWarp> GetCachedWarpLocations()
    {
        var now = _timing.RealTime;
        if (now >= _refreshWarpLocationsAt)
        {
            _cachedWarpLocations = GetLocationWarps().Take(MaxLocationWarps).ToList();
            _refreshWarpLocationsAt = now + TimeSpan.FromSeconds(1);
        }
        return _cachedWarpLocations;
    }

    private bool CanRequestWarpSnapshot(ICommonSession session)
    {
        var cooldown = _warpRequests.GetValue(session, static _ => new WarpRequestCooldown());
        var now = _timing.RealTime;
        if (now < cooldown.Next)
            return false;

        cooldown.Next = now + WarpRequestInterval;
        return true;
    }

    private sealed class WarpRequestCooldown
    {
        public TimeSpan Next;
    }
}

/// <summary>
/// Raised after GhostSystem has authorized and rate-limited a menu request.
/// </summary>
public sealed class GhostWarpSnapshotRequestedEvent(ICommonSession session) : EntityEventArgs
{
    public readonly ICommonSession Session = session;
}
// Arcane-End
