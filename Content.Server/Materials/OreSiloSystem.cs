using Content.Server.Pinpointer;
using Content.Shared.IdentityManagement;
using Content.Shared.Materials.OreSilo;
using Robust.Server.GameStates;
using System.Numerics; // Arcane
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility; // Arcane

namespace Content.Server.Materials;

/// <inheritdoc/>
public sealed partial class OreSiloSystem : SharedOreSiloSystem
{
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private PvsOverrideSystem _pvsOverride = default!;
    [Dependency] private SharedUserInterfaceSystem _userInterface = default!;

    private const float OreSiloPreloadRangeSquared = 225f; // ~1 screen

    private readonly HashSet<Entity<OreSiloClientComponent>> _clientLookup = new();
    private readonly HashSet<(NetEntity, string, string)> _clientInformation = new();
    // Arcane-Start: devices already added to the current UI list, to avoid duplicates without a linear scan.
    private readonly HashSet<NetEntity> _listedClients = new();
    // Arcane-End
    private readonly HashSet<EntityUid> _silosToAdd = new();
    private readonly HashSet<EntityUid> _silosToRemove = new();
    // Arcane-Start: silo overrides granted per player, so only those are released when the UI closes; the session
    // behind each grant, so overrides can be released even after the actor is gone.
    private readonly Dictionary<NetUserId, HashSet<EntityUid>> _grantedSilos = new();
    private readonly Dictionary<NetUserId, ICommonSession> _grantedSessions = new();
    private readonly HashSet<NetUserId> _staleSessions = new();
    // Arcane-End
    // Arcane-Start: per-tick snapshots, rebuilt once in Update instead of once per player.
    private readonly List<(EntityUid Grid, Vector2 Pos, EntityUid Silo)> _linkedDevices = new();
    private readonly List<(EntityUid Grid, EntityUid Silo, string Pool)> _siloEntries = new();
    private readonly HashSet<NetUserId> _activeSessions = new();
    private readonly HashSet<string> _openPools = new();
    // Arcane-End

    protected override void UpdateOreSiloUi(Entity<OreSiloComponent> ent)
    {
        if (!_userInterface.IsUiOpen(ent.Owner, OreSiloUiKey.Key))
            return;
        _clientLookup.Clear();
        _clientInformation.Clear();
        _listedClients.Clear(); // Arcane

        var xform = Transform(ent);

        // Arcane-Start: linked devices of the whole pool are listed on every silo of the pool, even out of range.
        var linkedQuery = EntityQueryEnumerator<OreSiloClientComponent>();
        while (linkedQuery.MoveNext(out var clientUid, out var clientComp))
        {
            if (clientComp.Silo is not { } linkedSilo || !IsPoolMember(ent, linkedSilo))
                continue;

            AddClientEntry(ent, clientUid, xform, linked: true);
        }

        // Unlinked devices are offered only when this silo can take them now (in its range).
        // Sneakily uses override with TComponent parameter
        _entityLookup.GetEntitiesInRange(xform.Coordinates, ent.Comp.Range, _clientLookup);
        foreach (var client in _clientLookup)
        {
            if (client.Comp.Silo != null || !CanTransmitMaterials((ent, ent, xform), client))
                continue;

            AddClientEntry(ent, client, xform, linked: false);
        }
        // Arcane-End

        // Arcane-Edit: pass a copy, since the shared set is cleared and refilled for the next silo of the pool.
        _userInterface.SetUiState(ent.Owner, OreSiloUiKey.Key, new OreSiloBuiState(new HashSet<(NetEntity, string, string)>(_clientInformation)));
    }

    // Arcane-Start: builds one list entry; a device already in the list (linked to this silo) is not added twice.
    private void AddClientEntry(Entity<OreSiloComponent> ent, EntityUid client, TransformComponent xform, bool linked)
    {
        var netEnt = GetNetEntity(client);
        if (!_listedClients.Add(netEnt))
            return;

        var name = Identity.Name(client, EntityManager);
        var beacon = _navMap.GetNearestBeaconString(client, onlyName: true);
        var inRange = CanTransmitMaterials((ent, ent, xform), client);

        var txt = Loc.GetString("ore-silo-ui-itemlist-entry",
            ("name", name),
            ("beacon", beacon),
            ("linked", linked),
            ("inRange", inRange));

        _clientInformation.Add((netEnt, txt, beacon));
    }

    private bool IsPoolMember(Entity<OreSiloComponent> ent, EntityUid silo)
    {
        return silo == ent.Owner || IsSamePool(ent, silo);
    }
    // Arcane-End

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Solving an annoying problem: we need to send the silo to people who are near the silo so that
        // Things don't start wildly mispredicting. We do this as cheaply as possible via grid-based local-pos checks.
        // Sloth okay-ed this in the interim until a better solution comes around.

        // Arcane-Start: linked devices and silos are gathered once per tick, not once per player.
        // Each player then only checks entries on their own grid, which bounds work by grid size, not player count.
        _linkedDevices.Clear();
        var clientQuery = EntityQueryEnumerator<OreSiloClientComponent, TransformComponent>();
        while (clientQuery.MoveNext(out _, out var clientComp, out var clientXform))
        {
            if (clientComp.Silo is not { } silo || clientXform.GridUid is not { } grid)
                continue;

            _linkedDevices.Add((grid, clientXform.LocalPosition, silo));
        }

        _siloEntries.Clear();
        var siloQuery = EntityQueryEnumerator<OreSiloComponent, TransformComponent>();
        while (siloQuery.MoveNext(out var siloUid, out var siloComp, out var siloXform))
        {
            if (siloXform.GridUid is { } siloGrid)
                _siloEntries.Add((siloGrid, siloUid, siloComp.PoolId));
        }

        _activeSessions.Clear();
        var actorQuery = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actorQuery.MoveNext(out var actorUid, out var actorComp, out var actorXform))
        {
            _activeSessions.Add(actorComp.PlayerSession.UserId);

            // A player with no grid (null grid) never receives overrides, and gets no grants.
            if (actorXform.GridUid is not { } actorGrid)
            {
                ReleaseAllGrants(actorComp.PlayerSession.UserId);
                continue;
            }

            _silosToAdd.Clear();
            _silosToRemove.Clear();

            foreach (var (grid, pos, silo) in _linkedDevices)
            {
                // Same-grid only, and only the preload radius decides whether the silo is sent.
                if (grid != actorGrid)
                    continue;

                if ((actorXform.LocalPosition - pos).LengthSquared() <= OreSiloPreloadRangeSquared)
                    _silosToAdd.Add(silo);
                else
                    _silosToRemove.Add(silo);
            }

            // Arcane-End

            // Arcane-Start: an open silo UI makes every silo of its pool on the player's grid visible, at any distance,
            // because the pooled total is computed on the client from all of them. The active pools come from the
            // player's own open UIs (GetActorUis), so the cost does not depend on distance or grid size.
            _openPools.Clear();
            foreach (var (ui, key) in _userInterface.GetActorUis(actorUid))
            {
                if (!Equals(key, OreSiloUiKey.Key) || !TryComp<OreSiloComponent>(ui, out var openSilo))
                    continue;

                if (Transform(ui).GridUid == actorGrid)
                    _openPools.Add(openSilo.PoolId);
            }

            var granted = _grantedSilos.GetOrNew(actorComp.PlayerSession.UserId);
            _grantedSessions[actorComp.PlayerSession.UserId] = actorComp.PlayerSession;

            if (_openPools.Count > 0)
            {
                foreach (var (siloGrid, siloUid, pool) in _siloEntries)
                {
                    if (siloGrid == actorGrid && _openPools.Contains(pool))
                        _silosToAdd.Add(siloUid);
                }
            }
            // Arcane-End

            // Arcane-Start: release what was granted but is no longer needed (UI closed and out of preload range).
            foreach (var silo in granted)
            {
                if (!_silosToAdd.Contains(silo))
                    _silosToRemove.Add(silo);
            }
            _silosToRemove.ExceptWith(_silosToAdd);

            foreach (var toRemove in _silosToRemove)
            {
                if (!granted.Remove(toRemove))
                    continue;

                _pvsOverride.RemoveSessionOverride(toRemove, actorComp.PlayerSession);
            }
            foreach (var toAdd in _silosToAdd)
            {
                if (granted.Add(toAdd))
                    _pvsOverride.AddSessionOverride(toAdd, actorComp.PlayerSession);
            }
            // Arcane-End

            if (granted.Count == 0)
            {
                _grantedSilos.Remove(actorComp.PlayerSession.UserId);
                _grantedSessions.Remove(actorComp.PlayerSession.UserId);
            }
        }

        // Players whose actor is gone (disconnect, or a grid-less body) lose their grants via the engine, not only
        // from our dictionary, so PVS stops sending the silos to them.
        // Arcane-Start: stale sessions are released via the engine, not just dropped from our dictionary.
        _staleSessions.Clear();
        foreach (var userId in _grantedSilos.Keys)
        {
            if (!_activeSessions.Contains(userId))
                _staleSessions.Add(userId);
        }
        foreach (var userId in _staleSessions)
        {
            ReleaseAllGrants(userId);
        }
        // Arcane-End
    }

    /// <summary>
    /// Removes every PVS override granted to a player through this system, using the engine's own removal call,
    /// and forgets the player's grant state.
    /// </summary>
    private void ReleaseAllGrants(NetUserId userId)
    {
        if (_grantedSilos.Remove(userId, out var silos) &&
            _grantedSessions.TryGetValue(userId, out var session))
        {
            foreach (var silo in silos)
            {
                _pvsOverride.RemoveSessionOverride(silo, session);
            }
        }

        _grantedSessions.Remove(userId);
    }
}
