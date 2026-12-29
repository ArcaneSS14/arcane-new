using System.Linq; // Arcane
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using JetBrains.Annotations;
using Robust.Shared.Utility;

namespace Content.Shared.Materials.OreSilo;

/// <summary>
/// Raised when the materials of a silo pool on a grid change. Subscribers refresh pool-dependent UIs.
/// </summary>
[ByRefEvent] // Arcane
public readonly record struct OreSilosChangedEvent(EntityUid Grid, string PoolId, IEnumerable<EntityUid> Clients); // Arcane

public abstract partial class SharedOreSiloSystem : EntitySystem
{
    [Dependency] private SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private SharedPowerReceiverSystem _powerReceiver = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<OreSiloClientComponent> _clientQuery = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        SubscribeLocalEvent<OreSiloComponent, ToggleOreSiloClientMessage>(OnToggleOreSiloClient);
        SubscribeLocalEvent<OreSiloComponent, ComponentShutdown>(OnSiloShutdown);
        Subs.BuiEvents<OreSiloComponent>(OreSiloUiKey.Key,
            subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnBoundUIOpened);
        });


        SubscribeLocalEvent<OreSiloClientComponent, GetStoredMaterialsEvent>(OnGetStoredMaterials);
        SubscribeLocalEvent<OreSiloClientComponent, ConsumeStoredMaterialsEvent>(OnConsumeStoredMaterials);
        SubscribeLocalEvent<OreSiloClientComponent, ComponentShutdown>(OnClientShutdown);

        // Arcane-Start: every powered silo on a grid shares one material pool; a change in any silo of a pool refreshes
        // the pool-dependent UIs (e.g. lathes), otherwise their cached pool total goes stale; the pool index is
        // rebuilt from links that survive a map load; a powered-state change and a grid change refresh the pool.
        SubscribeLocalEvent<OreSiloComponent, GetStoredMaterialsEvent>(OnGetPooledMaterials);
        SubscribeLocalEvent<OreSiloComponent, ConsumeStoredMaterialsEvent>(OnConsumePooledMaterials);
        SubscribeLocalEvent<OreSiloComponent, MaterialAmountChangedEvent>(OnPoolMaterialChanged);
        SubscribeLocalEvent<OreSiloClientComponent, ComponentStartup>(OnClientStartup);
        SubscribeLocalEvent<OreSiloComponent, PowerChangedEvent>(OnSiloPowerChanged);
        SubscribeLocalEvent<OreSiloComponent, EntParentChangedMessage>(OnSiloParentChanged);
        SubscribeLocalEvent<OreSiloComponent, ComponentStartup>(OnSiloStartup);
        SubscribeLocalEvent<OreSiloClientComponent, EntParentChangedMessage>(OnClientParentChanged);
        // Arcane-End

        // Arcane-Start: a linked device or a mobile silo (e.g. RevTelesphere) moving inside its grid can change
        // reachability without changing grid. Only transitions are reported, not every step.
        SubscribeLocalEvent<OreSiloClientComponent, MoveEvent>(OnClientMoved);
        SubscribeLocalEvent<OreSiloComponent, MoveEvent>(OnSiloMoved);
        // Arcane-End
    }

    // Arcane-Start: last known reachability states without heap allocations on MoveEvent:
    // - _lastInRange: whether the linked device can receive from its own silo (drives NotifyPoolChanged).
    // - _lastPoolReachHash: hash of pool silos on the grid that can reach the device (drives RefreshPoolUi).
    private readonly Dictionary<EntityUid, bool> _lastInRange = new();
    private readonly Dictionary<EntityUid, int> _lastPoolReachHash = new();

    private int ComputePoolReachHash(EntityUid client, EntityUid grid, string pool, EntityUid knownSilo, bool knownSiloInRange)
    {
        var reachHash = 0;
        if (_gridPoolSilos.TryGetValue((grid, pool), out var poolSilos))
        {
            foreach (var otherSilo in poolSilos)
            {
                var canReach = otherSilo == knownSilo
                    ? knownSiloInRange
                    : CanTransmitMaterials(new Entity<OreSiloComponent?, TransformComponent?>(otherSilo, null, null), client);

                if (canReach)
                    reachHash ^= HashCode.Combine(otherSilo);
            }
        }
        return reachHash;
    }

    private void UpdateClientReachability(EntityUid client, EntityUid silo)
    {
        var inRange = CanTransmitMaterials(new Entity<OreSiloComponent?, TransformComponent?>(silo, null, null), client);
        if (!_lastInRange.TryGetValue(client, out var previous))
        {
            _lastInRange[client] = inRange;
        }
        else if (inRange != previous)
        {
            _lastInRange[client] = inRange;
            NotifyPoolChanged(silo);
        }

        if (_transform.GetGrid(silo) is not { } grid || !TryComp<OreSiloComponent>(silo, out var siloComp))
            return;

        var reachHash = ComputePoolReachHash(client, grid, siloComp.PoolId, silo, inRange);
        if (!_lastPoolReachHash.TryGetValue(client, out var prevHash))
        {
            _lastPoolReachHash[client] = reachHash;
            RefreshPoolUi(silo);
            return;
        }

        if (reachHash != prevHash)
        {
            _lastPoolReachHash[client] = reachHash;
            RefreshPoolUi(silo);
        }
    }

    private void OnClientMoved(Entity<OreSiloClientComponent> ent, ref MoveEvent args)
    {
        if (ent.Comp.Silo is not { } silo)
        {
            _lastInRange.Remove(ent.Owner);
            _lastPoolReachHash.Remove(ent.Owner);
            return;
        }

        UpdateClientReachability(ent.Owner, silo);
    }

    private void OnSiloMoved(Entity<OreSiloComponent> ent, ref MoveEvent args)
    {
        foreach (var client in ent.Comp.Clients)
        {
            UpdateClientReachability(client, ent.Owner);
        }
    }
    // Arcane-End

    // Arcane-Start: index a device that was already linked when it loaded (e.g. from a saved map), and refresh the
    // pool-dependent UIs; a silo losing or regaining power changes its pool, so those UIs refresh too.
    private void OnClientStartup(Entity<OreSiloClientComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Silo is { } silo)
            IndexPoolClient(ent, silo);
    }

    private void OnSiloPowerChanged(Entity<OreSiloComponent> ent, ref PowerChangedEvent args)
    {
        NotifyPoolChanged(ent);
    }
    // Arcane-End

    // Arcane-Start: pool index per grid, kept in sync with OreSiloClientComponent.Silo, so a pool change touches only
    // the devices of that pool, not every lathe on the map. Each device and silo remembers the key it is filed under,
    // so a grid change can move it without knowing the old grid (EntParentChangedMessage only gives the old parent).
    private readonly Dictionary<(EntityUid Grid, string Pool), HashSet<EntityUid>> _poolClients = new();
    private readonly Dictionary<EntityUid, (EntityUid Grid, string Pool)> _clientKey = new();

    private readonly Dictionary<(EntityUid Grid, string Pool), HashSet<EntityUid>> _gridPoolSilos = new();
    private readonly Dictionary<EntityUid, (EntityUid Grid, string Pool)> _siloKey = new();
    // Arcane-End

    /// <summary>
    /// Registers a device as a member of the pool of the given silo.
    /// </summary>
    private void IndexPoolClient(EntityUid client, EntityUid silo)
    {
        var grid = _transform.GetGrid(silo);
        if (grid == null || !TryComp<OreSiloComponent>(silo, out var siloComp))
            return;

        UnfileClient(client);
        var key = (grid.Value, siloComp.PoolId);
        _poolClients.GetOrNew(key).Add(client);
        _clientKey[client] = key;
        // Arcane: baselines are taken at link time so the very first movement compares against them.
        var inRange = CanTransmitMaterials(new Entity<OreSiloComponent?, TransformComponent?>(silo, null, null), client);
        _lastInRange[client] = inRange;
        _lastPoolReachHash[client] = ComputePoolReachHash(client, grid.Value, siloComp.PoolId, silo, inRange);
    }

    /// <summary>
    /// Removes a device from the pool index of the given silo.
    /// </summary>
    private void UnindexPoolClient(EntityUid client, EntityUid silo)
    {
        UnfileClient(client);
    }

    private void UnfileClient(EntityUid client)
    {
        if (!_clientKey.Remove(client, out var key))
            return;

        if (_poolClients.TryGetValue(key, out var set))
        {
            set.Remove(client);
            if (set.Count == 0)
                _poolClients.Remove(key);
        }
    }

    // Arcane-Start: remember where a silo is filed when it starts; a silo placed on a grid later is filed on that move.
    private void OnSiloStartup(Entity<OreSiloComponent> ent, ref ComponentStartup args)
    {
        FileSilo(ent.Owner);
    }
    // Arcane-End

    // Arcane-Start: a silo or device that changes grid moves its pool entries to the new grid, then the pool refreshes.
    private void OnSiloParentChanged(Entity<OreSiloComponent> ent, ref EntParentChangedMessage args)
    {
        RefilePool(ent.Owner, ent.Comp.PoolId);
    }
    // Arcane-End

    // Arcane-Start: a linked device that moves to another grid leaves the old pool. Its open UI must get a fresh
    // snapshot of the old pool, because the device is no longer a member and its cached total would be stale.
    private void OnClientParentChanged(Entity<OreSiloClientComponent> ent, ref EntParentChangedMessage args)
    {
        if (!_clientKey.TryGetValue(ent.Owner, out var oldKey))
        {
            if (ent.Comp.Silo is { } silo)
                IndexPoolClient(ent, silo);
            return;
        }

        UnfileClient(ent.Owner);
        NotifyGridPool(oldKey.Grid, oldKey.Pool, new List<EntityUid> { ent.Owner });

        if (ent.Comp.Silo is { } linked)
            IndexPoolClient(ent, linked);
    }
    // Arcane-End

    /// <summary>
    /// Re-files every device linked to a silo whose grid changed, and notifies both the old and the new pool.
    /// </summary>
    private void RefilePool(EntityUid silo, string pool)
    {
        // Notify the old pool even when the moved silo has no devices: the silo's own key is remembered separately.
        var clients = SiloClients(silo);
        var oldKeys = new HashSet<(EntityUid Grid, string Pool)>();
        if (_siloKey.TryGetValue(silo, out var siloOldKey))
            oldKeys.Add(siloOldKey);
        foreach (var client in clients)
        {
            if (_clientKey.TryGetValue(client, out var oldKey))
                oldKeys.Add(oldKey);
        }

        // Arcane-Start: update indices before notifying old pools so CollectPoolSilos excludes the moved silo from
        // the old pool's snapshot.
        FileSilo(silo);
        foreach (var client in clients)
        {
            if (TryComp<OreSiloClientComponent>(client, out var clientComp) && clientComp.Silo == silo)
                IndexPoolClient(client, silo);
        }

        foreach (var key in oldKeys)
        {
            NotifyGridPool(key.Grid, key.Pool, clients);
        }

        NotifyPoolChanged(silo);
        // The silo windows of the old pool still list devices that left it, and the moved silo's own
        // window must show its new pool. Refresh only the silos filed under the old and new pool keys.
        var affected = new HashSet<(EntityUid Grid, string Pool)>(oldKeys);
        if (_siloKey.TryGetValue(silo, out var newKey))
            affected.Add(newKey);
        RefreshPoolSilos(affected);
        // Arcane-End
    }

    // Arcane-Start: refreshes the open windows of silos filed under the given grid and pool keys, using the O(1)
    // grid-pool silo index instead of walking every silo on the map.
    private void RefreshPoolSilos(HashSet<(EntityUid Grid, string Pool)> keys)
    {
        foreach (var key in keys)
        {
            if (!_gridPoolSilos.TryGetValue(key, out var silos))
                continue;

            foreach (var siloUid in silos)
            {
                if (TryComp<OreSiloComponent>(siloUid, out var comp))
                    UpdateOreSiloUi((siloUid, comp));
            }
        }
    }
    // Arcane-End

    // Arcane-Start: remembers the grid and pool a silo is filed under, so a later grid change can notify the old pool.
    private void FileSilo(EntityUid silo)
    {
        UnfileSilo(silo);

        var grid = _transform.GetGrid(silo);
        if (grid == null || !TryComp<OreSiloComponent>(silo, out var comp))
            return;

        var key = (grid.Value, comp.PoolId);
        _siloKey[silo] = key;
        _gridPoolSilos.GetOrNew(key).Add(silo);
    }

    private void UnfileSilo(EntityUid silo)
    {
        if (!_siloKey.Remove(silo, out var key))
            return;

        if (_gridPoolSilos.TryGetValue(key, out var set))
        {
            set.Remove(silo);
            if (set.Count == 0)
                _gridPoolSilos.Remove(key);
        }
    }
    // Arcane-End

    private List<EntityUid> SiloClients(EntityUid silo)
    {
        return TryComp<OreSiloComponent>(silo, out var comp) ? comp.Clients.ToList() : new List<EntityUid>();
    }

    // Arcane-Start: a silo-lathe of the pool (e.g. a second revolution telesphere) is not a pool client, so every silo
    // filed under this grid and pool is added as a recipient too; otherwise its open UI keeps a stale total.
    private void NotifyGridPool(EntityUid grid, string pool, List<EntityUid> extra)
    {
        var targets = GetPoolClients(grid, pool).ToList();
        if (_gridPoolSilos.TryGetValue((grid, pool), out var silos))
        {
            foreach (var otherSilo in silos)
            {
                if (!targets.Contains(otherSilo))
                    targets.Add(otherSilo);
            }
        }
        targets.AddRange(extra);
        var changed = new OreSilosChangedEvent(grid, pool, targets);
        RaiseLocalEvent(ref changed);
    }
    // Arcane-End

    /// <summary>
    /// Devices currently linked to any silo of the given pool on the given grid.
    /// </summary>
    protected IEnumerable<EntityUid> GetPoolClients(EntityUid grid, string pool)
    {
        return _poolClients.TryGetValue((grid, pool), out var set) ? set : Enumerable.Empty<EntityUid>();
    }

    private void OnToggleOreSiloClient(Entity<OreSiloComponent> ent, ref ToggleOreSiloClientMessage args)
    {
        var client = GetEntity(args.Client);

        if (!_clientQuery.TryComp(client, out var clientComp))
            return;

        // Arcane-Edit-Start: a device is disconnected in one click, but only from a silo of the same pool.
        // A device linked to a silo on another grid or pool is not this silo's to disconnect.
        if (clientComp.Silo is { } current)
        {
            // The device must itself be on this silo's grid, not only the silos being on the same pool.
            if (!IsSamePool(ent, current) || _transform.GetGrid(client) != _transform.GetGrid(ent.Owner))
                return;

            if (TryComp<OreSiloComponent>(current, out var currentSilo))
            {
                currentSilo.Clients.Remove(client);
                Dirty(current, currentSilo);
            }
            // Arcane-Edit-End

            // Arcane-Start: clear the link and unindex before notifying, then include the detached client explicitly
            // so its open UI takes a fresh snapshot without the old pool's materials.
            UnindexPoolClient(client, current);
            clientComp.Silo = null;
            Dirty(client, clientComp);

            if (_transform.GetGrid(current) is { } currentGrid && TryComp<OreSiloComponent>(current, out var siloComp))
                NotifyGridPool(currentGrid, siloComp.PoolId, new List<EntityUid> { client });

            RefreshPoolUi(ent);
            NotifyPoolChanged(ent);
            // Arcane-End
            return;
        }

        if (!CanTransmitMaterials((ent, ent), client))
            return;

        var clientMats = _materialStorage.GetStoredMaterials(client, true);
        var inverseMats = new Dictionary<string, int>();
        foreach (var (mat, amount) in clientMats)
        {
            inverseMats.Add(mat, -amount);
        }
        _materialStorage.TryChangeMaterialAmount(client, inverseMats, localOnly: true);
        _materialStorage.TryChangeMaterialAmount(ent.Owner, clientMats);

        ent.Comp.Clients.Add(client);
        Dirty(ent);
        clientComp.Silo = ent;
        IndexPoolClient(client, ent); // Arcane
        Dirty(client, clientComp);

        RefreshPoolUi(ent);
        NotifyPoolChanged(ent); // Arcane: the pool's member set changed, so pool-dependent lathes refresh too
    }

    // Arcane-Start: material changes in a silo notify every pool-dependent UI on the same grid, only when it fires.
    private void OnPoolMaterialChanged(Entity<OreSiloComponent> ent, ref MaterialAmountChangedEvent args)
    {
        if (_suppressPoolNotify)
            return; // the withdrawal in progress notifies once when it finishes

        NotifyPoolChanged(ent);
    }
    // Arcane-End

    // Arcane-Start: a link change affects every silo window of the pool, using the O(1) grid-pool silo index.
    private void RefreshPoolUi(EntityUid silo)
    {
        var grid = _transform.GetGrid(silo);
        if (grid == null || !TryComp<OreSiloComponent>(silo, out var siloComp))
            return;

        if (!_gridPoolSilos.TryGetValue((grid.Value, siloComp.PoolId), out var silos))
            return;

        foreach (var uid in silos)
        {
            if (TryComp<OreSiloComponent>(uid, out var comp))
                UpdateOreSiloUi((uid, comp));
        }
    }
    // Arcane-End

    private void OnBoundUIOpened(Entity<OreSiloComponent> ent, ref BoundUIOpenedEvent args)
    {
        UpdateOreSiloUi(ent);
    }

    private void OnSiloShutdown(Entity<OreSiloComponent> ent, ref ComponentShutdown args)
    {
        // Arcane-Start: collect the detached devices first, clear their links, then send one snapshot to them. A
        // snapshot taken before the links are cleared would still read the old pool.
        var detached = new List<EntityUid>();
        // Arcane-End
        var grid = _transform.GetGrid(ent.Owner);
        var pool = ent.Comp.PoolId;

        foreach (var client in ent.Comp.Clients)
        {
            if (!_clientQuery.TryComp(client, out var comp))
                continue;

            detached.Add(client);
            UnindexPoolClient(client, ent);
            comp.Silo = null;
            Dirty(client, comp);
        }

        // Arcane-Start: the silo leaves the pool's total even when it had no devices of its own, so the pool always
        // refreshes. Its devices are included so that they, too, get a snapshot after their links were cleared.
        // The silo's filing is forgotten before notifying, so the removed silo is not a recipient of its own change.
        UnfileSilo(ent.Owner);
        if (grid != null)
            NotifyGridPool(grid.Value, pool, detached);
        // Arcane-End
    }

    protected virtual void UpdateOreSiloUi(Entity<OreSiloComponent> ent)
    {

    }

    private void OnGetStoredMaterials(Entity<OreSiloClientComponent> ent, ref GetStoredMaterialsEvent args)
    {
        if (args.LocalOnly)
            return;

        if (ent.Comp.Silo is not { } silo)
            return;

        if (!CanTransmitMaterials(silo, ent))
            return;

        var materials = _materialStorage.GetStoredMaterials(silo);

        foreach (var (mat, amount) in materials)
        {
            // Don't supply materials that they don't usually have access to.
            if (!_materialStorage.IsMaterialWhitelisted((args.Entity, args.Entity), mat))
                continue;

            var existing = args.Materials.GetOrNew(mat);
            args.Materials[mat] = existing + amount;
        }
    }

    private void OnConsumeStoredMaterials(Entity<OreSiloClientComponent> ent, ref ConsumeStoredMaterialsEvent args)
    {
        if (args.LocalOnly)
            return;

        if (ent.Comp.Silo is not { } silo || !TryComp<MaterialStorageComponent>(silo, out var materialStorage))
            return;

        if (!CanTransmitMaterials(silo, ent))
            return;

        foreach (var (mat, amount) in args.Materials)
        {
            if (!_materialStorage.TryChangeMaterialAmount(silo, mat, amount, materialStorage))
                continue;
            args.Materials[mat] = 0;
        }
    }

    // Arcane-Start: shared material pool of all powered silos on the same grid.
    private readonly List<Entity<MaterialStorageComponent>> _poolSilos = new();
    // Arcane-End

    /// <summary>
    /// Fills <see cref="_poolSilos"/> with <paramref name="silo"/> followed by the other powered silos on its grid.
    /// Leaves it empty when <paramref name="silo"/> is unpowered.
    /// </summary>
    private void CollectPoolSilos(EntityUid silo)
    {
        _poolSilos.Clear();

        if (!TryComp<MaterialStorageComponent>(silo, out var own) ||
            !TryComp<OreSiloComponent>(silo, out var siloComp) ||
            !_powerReceiver.IsPowered(silo))
            return;

        _poolSilos.Add((silo, own));

        var grid = _transform.GetGrid(silo);
        if (grid == null || !_gridPoolSilos.TryGetValue((grid.Value, siloComp.PoolId), out var poolSilos))
            return;

        foreach (var uid in poolSilos)
        {
            if (uid == silo || !TryComp<MaterialStorageComponent>(uid, out var storage) || !_powerReceiver.IsPowered(uid))
                continue;

            _poolSilos.Add((uid, storage));
        }
    }

    /// <summary>
    /// Two silos share a pool when they are on the same non-null grid and have the same <see cref="OreSiloComponent.PoolId"/>.
    /// </summary>
    protected bool IsSamePool(Entity<OreSiloComponent> silo, EntityUid other)
    {
        if (!TryComp<OreSiloComponent>(other, out var otherComp) || otherComp.PoolId != silo.Comp.PoolId)
            return false;

        var grid = _transform.GetGrid(silo.Owner);
        return grid != null && grid == _transform.GetGrid(other);
    }

    /// <summary>
    /// Adds the materials of the other silos in the pool to what this silo reports.
    /// </summary>
    private void OnGetPooledMaterials(Entity<OreSiloComponent> ent, ref GetStoredMaterialsEvent args)
    {
        if (args.LocalOnly)
            return;

        CollectPoolSilos(ent);
        foreach (var silo in _poolSilos)
        {
            if (silo.Owner == ent.Owner)
                continue;

            foreach (var (mat, amount) in silo.Comp.Storage)
            {
                var existing = args.Materials.GetOrNew(mat);
                args.Materials[mat] = existing + amount;
            }
        }
    }

    /// <summary>
    /// Withdrawals are taken from the pool, starting with this silo. Additions stay on this silo.
    /// </summary>
    private void OnConsumePooledMaterials(Entity<OreSiloComponent> ent, ref ConsumeStoredMaterialsEvent args)
    {
        if (args.LocalOnly)
            return;

        CollectPoolSilos(ent);
        if (_poolSilos.Count == 0)
            return;

        // Arcane-Start: the pool list is only read here. Each change raises MaterialAmountChangedEvent, which must not
        // re-enter CollectPoolSilos while we enumerate it. Pool notifications are deferred until after the loop.
        var withdrawn = false;
        var silos = _poolSilos.ToList(); // local copy: nested notifications may rebuild the shared list
        _suppressPoolNotify = true;
        foreach (var mat in args.Materials.Keys.ToList())
        {
            var amount = args.Materials[mat];
            if (amount >= 0)
                continue;

            var deficit = -amount;
            foreach (var silo in silos)
            {
                if (deficit <= 0)
                    break;

                var have = _materialStorage.GetMaterialAmount(silo.Owner, mat, silo.Comp, localOnly: true);
                if (have <= 0)
                    continue;

                var take = Math.Min(have, deficit);
                if (!_materialStorage.TryChangeMaterialAmount(silo.Owner, mat, -take, silo.Comp, localOnly: true))
                    continue;

                deficit -= take;
                withdrawn = true;
            }

            // The withdrawal is already applied to the pool, so the base storage must not apply it again.
            args.Materials[mat] = 0;
        }
        _suppressPoolNotify = false;

        if (withdrawn)
            NotifyPoolChanged(ent);
        // Arcane-End
    }

    // Arcane-Start: set while a pool withdrawal runs, so per-silo change events do not refresh the pool mid-operation.
    private bool _suppressPoolNotify;
    // Arcane-End

    /// <summary>
    /// Raises one pool notification for the grid of the given silo, after the operation that changed it has finished.
    /// </summary>
    private void NotifyPoolChanged(EntityUid silo)
    {
        var grid = _transform.GetGrid(silo);
        if (grid == null || !TryComp<OreSiloComponent>(silo, out var comp))
            return;

        // Arcane-Start: a silo that is also a lathe (e.g. the revolution telesphere) cannot be a pool client, so every
        // silo of this pool on the grid is added explicitly; otherwise a second lathe-silo's open UI keeps a stale total.
        var targets = GetPoolClients(grid.Value, comp.PoolId).ToList();
        if (_gridPoolSilos.TryGetValue((grid.Value, comp.PoolId), out var silos))
        {
            foreach (var otherSilo in silos)
            {
                if (!targets.Contains(otherSilo))
                    targets.Add(otherSilo);
            }
        }

        var changed = new OreSilosChangedEvent(grid.Value, comp.PoolId, targets);
        RaiseLocalEvent(ref changed);
        // Arcane-End
    }

    private void OnClientShutdown(Entity<OreSiloClientComponent> ent, ref ComponentShutdown args)
    {
        _lastInRange.Remove(ent.Owner); // Arcane
        _lastPoolReachHash.Remove(ent.Owner); // Arcane

        if (!TryComp<OreSiloComponent>(ent.Comp.Silo, out var silo))
            return;

        UnindexPoolClient(ent, ent.Comp.Silo.Value); // Arcane
        silo.Clients.Remove(ent);
        Dirty(ent.Comp.Silo.Value, silo);

        // Arcane-Edit: refresh every open window of the pool after the device is removed from the list.
        RefreshPoolUi(ent.Comp.Silo.Value);
    }

    /// <summary>
    /// Checks if a given client fulfills the criteria to link/receive materials from an ore silo.
    /// </summary>
    [PublicAPI]
    public bool CanTransmitMaterials(Entity<OreSiloComponent?, TransformComponent?> silo, EntityUid client)
    {
        // <Trauma> - prevent stack overflow if a bad silo prototype links to itself or in a cycle
        if (HasComp<OreSiloComponent>(client))
            return false;
        // </Trauma>
        if (!Resolve(silo, ref silo.Comp1, ref silo.Comp2))
            return false;

        if (!_powerReceiver.IsPowered(silo.Owner))
            return false;

        if (_transform.GetGrid(client) != _transform.GetGrid(silo.Owner))
            return false;

        if (!_transform.InRange((silo.Owner, silo.Comp2), client, silo.Comp1.Range))
            return false;

        return true;
    }
}
