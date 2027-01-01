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

        // Arcane-Start: pool synchronization, indexing, and grid-change handling.
        SubscribeLocalEvent<OreSiloComponent, GetStoredMaterialsEvent>(OnGetPooledMaterials);
        SubscribeLocalEvent<OreSiloComponent, ConsumeStoredMaterialsEvent>(OnConsumePooledMaterials);
        SubscribeLocalEvent<OreSiloComponent, MaterialAmountChangedEvent>(OnPoolMaterialChanged);
        SubscribeLocalEvent<OreSiloClientComponent, ComponentStartup>(OnClientStartup);
        SubscribeLocalEvent<OreSiloComponent, PowerChangedEvent>(OnSiloPowerChanged);
        SubscribeLocalEvent<OreSiloComponent, EntParentChangedMessage>(OnSiloParentChanged);
        SubscribeLocalEvent<OreSiloComponent, ComponentStartup>(OnSiloStartup);
        SubscribeLocalEvent<OreSiloClientComponent, EntParentChangedMessage>(OnClientParentChanged);
        // Arcane-End
    }

    // Arcane-Start: pool index per grid/pool and batch notification coalescing.
    private readonly Dictionary<(EntityUid Grid, string Pool), HashSet<EntityUid>> _poolClients = new();
    private readonly Dictionary<EntityUid, (EntityUid Grid, string Pool)> _clientKey = new();

    private readonly Dictionary<(EntityUid Grid, string Pool), HashSet<EntityUid>> _gridPoolSilos = new();
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _gridSilos = new();
    private readonly Dictionary<EntityUid, (EntityUid Grid, string Pool)> _siloKey = new();

    private int _batchDepth;
    private readonly HashSet<(EntityUid Grid, string Pool)> _batchedPools = new();
    private readonly List<(EntityUid Grid, string Pool)> _batchFlushBuffer = new();

    /// <summary>
    /// Defers pool change events until <see cref="EndPoolBatch"/> is called, coalescing duplicates.
    /// </summary>
    public void BeginPoolBatch()
    {
        _batchDepth++;
    }

    /// <summary>
    /// Flushes deferred pool change notifications once the outermost batch completes.
    /// </summary>
    public void EndPoolBatch()
    {
        if (_batchDepth <= 0)
            return;

        _batchDepth--;
        if (_batchDepth > 0 || _batchedPools.Count == 0)
            return;

        _batchFlushBuffer.Clear();
        _batchFlushBuffer.AddRange(_batchedPools);
        _batchedPools.Clear();

        foreach (var (grid, pool) in _batchFlushBuffer)
        {
            RaisePoolChanged(grid, pool);
        }

        _batchFlushBuffer.Clear();
    }

    private void OnClientStartup(Entity<OreSiloClientComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Silo is { } silo)
            IndexPoolClient(ent, silo);
    }

    private void OnSiloPowerChanged(Entity<OreSiloComponent> ent, ref PowerChangedEvent args)
    {
        NotifyPoolChanged(ent);
    }

    private void IndexPoolClient(EntityUid client, EntityUid silo)
    {
        UnfileClient(client);

        var grid = _transform.GetGrid(silo);
        if (grid == null || !TryComp<OreSiloComponent>(silo, out var siloComp))
            return;

        var key = (grid.Value, siloComp.PoolId);
        _poolClients.GetOrNew(key).Add(client);
        _clientKey[client] = key;
    }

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

    private void OnSiloStartup(Entity<OreSiloComponent> ent, ref ComponentStartup args)
    {
        FileSilo(ent.Owner);
    }

    private void OnSiloParentChanged(Entity<OreSiloComponent> ent, ref EntParentChangedMessage args)
    {
        RefilePool(ent.Owner);
    }

    // Arcane-Start
    private void OnClientParentChanged(Entity<OreSiloClientComponent> ent, ref EntParentChangedMessage args)
    {
        if (ent.Comp.Silo is { } silo && _transform.GetGrid(ent.Owner) != _transform.GetGrid(silo))
        {
            UnfileClient(ent.Owner);

            if (TryComp<OreSiloComponent>(silo, out var siloComp))
            {
                siloComp.Clients.Remove(ent.Owner);
                Dirty(silo, siloComp);
            }

            ent.Comp.Silo = null;
            Dirty(ent.Owner, ent.Comp);

            if (_transform.GetGrid(silo) is { } oldSiloGrid && TryComp<OreSiloComponent>(silo, out var oldSiloComp))
            {
                NotifyGridPool(oldSiloGrid, oldSiloComp.PoolId, new List<EntityUid> { ent.Owner });
                RefreshGridSiloUis(oldSiloGrid);
            }
            return;
        }

        if (!_clientKey.TryGetValue(ent.Owner, out var oldKey))
        {
            if (ent.Comp.Silo is { } currentSilo)
                IndexPoolClient(ent, currentSilo);
            return;
        }

        UnfileClient(ent.Owner);
        NotifyGridPool(oldKey.Grid, oldKey.Pool, new List<EntityUid> { ent.Owner });

        if (ent.Comp.Silo is { } linked)
            IndexPoolClient(ent, linked);
    }
    // Arcane-End

    private void RefilePool(EntityUid silo)
    {
        var clients = SiloClients(silo);
        var oldKeys = new HashSet<(EntityUid Grid, string Pool)>();
        if (_siloKey.TryGetValue(silo, out var siloOldKey))
            oldKeys.Add(siloOldKey);
        foreach (var client in clients)
        {
            if (_clientKey.TryGetValue(client, out var oldKey))
                oldKeys.Add(oldKey);
        }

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

        var affectedGrids = new HashSet<EntityUid>();
        foreach (var key in oldKeys)
            affectedGrids.Add(key.Grid);
        if (_siloKey.TryGetValue(silo, out var newKey))
            affectedGrids.Add(newKey.Grid);
        foreach (var grid in affectedGrids)
            RefreshGridSiloUis(grid);
    }

    private void FileSilo(EntityUid silo)
    {
        UnfileSilo(silo);

        var grid = _transform.GetGrid(silo);
        if (grid == null || !TryComp<OreSiloComponent>(silo, out var comp))
            return;

        var key = (grid.Value, comp.PoolId);
        _siloKey[silo] = key;
        _gridPoolSilos.GetOrNew(key).Add(silo);
        _gridSilos.GetOrNew(grid.Value).Add(silo);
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

        if (_gridSilos.TryGetValue(key.Grid, out var gridSet))
        {
            gridSet.Remove(silo);
            if (gridSet.Count == 0)
                _gridSilos.Remove(key.Grid);
        }
    }

    private List<EntityUid> SiloClients(EntityUid silo)
    {
        return TryComp<OreSiloComponent>(silo, out var comp) ? comp.Clients.ToList() : new List<EntityUid>();
    }

    private void NotifyGridPool(EntityUid grid, string pool, List<EntityUid>? extra = null)
    {
        if (_batchDepth > 0 && (extra == null || extra.Count == 0))
        {
            _batchedPools.Add((grid, pool));
            return;
        }

        RaisePoolChanged(grid, pool, extra);
    }

    private void RaisePoolChanged(EntityUid grid, string pool, List<EntityUid>? extra = null)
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
        if (extra != null)
            targets.AddRange(extra);

        var changed = new OreSilosChangedEvent(grid, pool, targets);
        RaiseLocalEvent(ref changed);
    }

    /// <summary>
    /// Devices currently linked to any silo of the given pool on the given grid.
    /// </summary>
    protected IEnumerable<EntityUid> GetPoolClients(EntityUid grid, string pool)
    {
        return _poolClients.TryGetValue((grid, pool), out var set) ? set : Enumerable.Empty<EntityUid>();
    }
    // Arcane-End

    private void OnToggleOreSiloClient(Entity<OreSiloComponent> ent, ref ToggleOreSiloClientMessage args)
    {
        var client = GetEntity(args.Client);

        if (!_clientQuery.TryComp(client, out var clientComp))
            return;

        // Arcane-Edit-Start: disconnect only within the same grid and pool, then refresh the detached client.
        if (clientComp.Silo is { } current)
        {
            if (!IsSamePool(ent, current) || _transform.GetGrid(client) != _transform.GetGrid(ent.Owner))
                return;

            if (TryComp<OreSiloComponent>(current, out var currentSilo))
            {
                currentSilo.Clients.Remove(client);
                Dirty(current, currentSilo);
            }

            UnindexPoolClient(client, current);
            clientComp.Silo = null;
            Dirty(client, clientComp);

            if (_transform.GetGrid(current) is { } currentGrid && TryComp<OreSiloComponent>(current, out var siloComp))
                NotifyGridPool(currentGrid, siloComp.PoolId, new List<EntityUid> { client });

            RefreshPoolUi(ent);
            NotifyPoolChanged(ent);
            return;
        }
        // Arcane-Edit-End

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
        NotifyPoolChanged(ent); // Arcane
    }

    // Arcane-Start: notify pool UIs on material changes and refresh grid silo UIs on link changes.
    private void OnPoolMaterialChanged(Entity<OreSiloComponent> ent, ref MaterialAmountChangedEvent args)
    {
        NotifyPoolChanged(ent);
    }

    private void RefreshPoolUi(EntityUid silo)
    {
        if (_transform.GetGrid(silo) is { } grid)
            RefreshGridSiloUis(grid);
    }

    private void RefreshGridSiloUis(EntityUid grid)
    {
        if (!_gridSilos.TryGetValue(grid, out var silos))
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
        // Arcane-Start: collect detached clients and grid/pool info before clearing links.
        var detached = new List<EntityUid>();
        var grid = _transform.GetGrid(ent.Owner);
        var pool = ent.Comp.PoolId;
        // Arcane-End

        foreach (var client in ent.Comp.Clients)
        {
            if (!_clientQuery.TryComp(client, out var comp))
                continue;

            detached.Add(client); // Arcane
            UnindexPoolClient(client, ent); // Arcane
            comp.Silo = null;
            Dirty(client, comp);
        }

        // Arcane-Start: unfile the removed silo before notifying the grid pool.
        UnfileSilo(ent.Owner);
        if (grid != null)
        {
            NotifyGridPool(grid.Value, pool, detached);
            RefreshGridSiloUis(grid.Value);
        }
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

        var silos = _poolSilos.ToList();
        BeginPoolBatch();
        try
        {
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
                }

                args.Materials[mat] = 0;
            }
        }
        finally
        {
            EndPoolBatch();
        }
    }

    /// <summary>
    /// Raises one pool notification for the grid of the given silo, after the operation that changed it has finished.
    /// </summary>
    protected void NotifyPoolChanged(EntityUid silo)
    {
        var grid = _transform.GetGrid(silo);
        if (grid == null || !TryComp<OreSiloComponent>(silo, out var comp))
            return;

        NotifyGridPool(grid.Value, comp.PoolId);
    }
    // Arcane-End

    private void OnClientShutdown(Entity<OreSiloClientComponent> ent, ref ComponentShutdown args)
    {
        var grid = _transform.GetGrid(ent.Owner); // Arcane

        if (!TryComp<OreSiloComponent>(ent.Comp.Silo, out var silo))
        {
            // Arcane-Start
            if (grid != null)
                RefreshGridSiloUis(grid.Value);
            // Arcane-End
            return;
        }

        UnindexPoolClient(ent, ent.Comp.Silo.Value); // Arcane
        silo.Clients.Remove(ent);
        Dirty(ent.Comp.Silo.Value, silo);

        RefreshPoolUi(ent.Comp.Silo.Value); // Arcane-Edit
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
