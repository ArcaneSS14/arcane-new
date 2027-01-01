using Content.Server.Pinpointer;
using Content.Shared.IdentityManagement;
using Content.Shared.Materials.OreSilo;
using Robust.Server.GameStates;
using System.Numerics; // Arcane
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility; // Arcane
using Content.Shared.Construction.Components; // Arcane

namespace Content.Server.Materials;

/// <inheritdoc/>
public sealed partial class OreSiloSystem : SharedOreSiloSystem
{
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private PvsOverrideSystem _pvsOverride = default!;
    [Dependency] private SharedUserInterfaceSystem _userInterface = default!;

    private const float OreSiloPreloadRangeSquared = 225f; // ~1 screen
    private const float UpdateInterval = 0.5f; // Arcane: throttle periodic PVS and open UI refreshes

    private readonly HashSet<Entity<OreSiloClientComponent>> _clientLookup = new();
    private readonly HashSet<(NetEntity, string, string)> _clientInformation = new();
    private readonly HashSet<NetEntity> _listedClients = new(); // Arcane
    private readonly HashSet<EntityUid> _silosToAdd = new();
    private readonly HashSet<EntityUid> _silosToRemove = new();
    // Arcane-Start: per-player PVS overrides and throttled tick snapshots.
    private readonly Dictionary<NetUserId, HashSet<EntityUid>> _grantedSilos = new();
    private readonly Dictionary<NetUserId, ICommonSession> _grantedSessions = new();
    private readonly HashSet<NetUserId> _staleSessions = new();
    private readonly List<(EntityUid Grid, Vector2 Pos, EntityUid Silo)> _linkedDevices = new();
    private readonly List<(EntityUid Grid, EntityUid Silo, string Pool)> _siloEntries = new();
    private readonly HashSet<NetUserId> _activeSessions = new();
    private readonly HashSet<string> _openPools = new();
    private float _updateAccumulator;
    // Arcane-End

    protected override void UpdateOreSiloUi(Entity<OreSiloComponent> ent)
    {
        if (!_userInterface.IsUiOpen(ent.Owner, OreSiloUiKey.Key))
            return;
        _clientLookup.Clear();
        _clientInformation.Clear();
        _listedClients.Clear(); // Arcane

        var xform = Transform(ent);

        // Arcane-Start: list linked devices across the whole pool, then unlinked devices in range.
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

        _userInterface.SetUiState(ent.Owner, OreSiloUiKey.Key, new OreSiloBuiState(new HashSet<(NetEntity, string, string)>(_clientInformation))); // Arcane-Edit
    }

    // Arcane-Start: builds a unique client entry for the silo UI list.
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

        // Arcane-Start: run PVS override sync and open silo UI refresh at a fixed interval instead of every tick.
        _updateAccumulator += frameTime;
        if (_updateAccumulator < UpdateInterval)
            return;
        _updateAccumulator = 0f;

        var openSiloQuery = EntityQueryEnumerator<OreSiloComponent>();
        while (openSiloQuery.MoveNext(out var siloUid, out var siloComp))
        {
            if (_userInterface.IsUiOpen(siloUid, OreSiloUiKey.Key))
                UpdateOreSiloUi((siloUid, siloComp));
        }

        // Gather linked devices and silos once per interval instead of once per player.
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

        if (_linkedDevices.Count == 0 && _siloEntries.Count == 0 && _grantedSilos.Count == 0)
            return;

        _activeSessions.Clear();
        var actorQuery = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actorQuery.MoveNext(out var actorUid, out var actorComp, out var actorXform))
        {
            _activeSessions.Add(actorComp.PlayerSession.UserId);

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

            _openPools.Clear();
            // Arcane-Start
            foreach (var (ui, key) in _userInterface.GetActorUis(actorUid))
            {
                if (Equals(key, OreSiloUiKey.Key) && TryComp<OreSiloComponent>(ui, out var openSilo))
                {
                    if (Transform(ui).GridUid == actorGrid)
                        _openPools.Add(openSilo.PoolId);
                }
                else if (Equals(key, FlatpackCreatorUIKey.Key) &&
                         TryComp<OreSiloClientComponent>(ui, out var client) &&
                         client.Silo is { } linkedSilo &&
                         TryComp<OreSiloComponent>(linkedSilo, out var linkedSiloComp))
                {
                    if (Transform(ui).GridUid == actorGrid && Transform(linkedSilo).GridUid == actorGrid)
                        _openPools.Add(linkedSiloComp.PoolId);
                }
            }
            // Arcane-End

            if (_silosToAdd.Count == 0 && _openPools.Count == 0 && !_grantedSilos.ContainsKey(actorComp.PlayerSession.UserId))
                continue;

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

            if (granted.Count == 0)
            {
                _grantedSilos.Remove(actorComp.PlayerSession.UserId);
                _grantedSessions.Remove(actorComp.PlayerSession.UserId);
            }
        }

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

    // Arcane-Start: releases all PVS overrides granted to a player session.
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
    // Arcane-End
}
