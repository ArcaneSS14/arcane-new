using System.Linq;
using Content.Server.Store.Systems;
using Content.Shared.AlertLevel;
using Content.Shared.Station.Systems;
using Content.Shared.Store;
using Content.Shared.Store.Components;

namespace Content.Arcane.Server.Store;

/// <summary>
/// Refreshes open stores whose listings depend on their station's alert.
/// </summary>
public sealed partial class StoreAlertLevelRefreshSystem : EntitySystem
{
    [Dependency] private StoreSystem _stores = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AlertLevelChangedEvent>(OnAlertLevelChanged);
    }

    private void OnAlertLevelChanged(ref AlertLevelChangedEvent args)
    {
        HashSet<EntityUid> refreshed = [];
        var stores = EntityQueryEnumerator<StoreComponent, UserInterfaceComponent>();
        while (stores.MoveNext(out var uid, out var store, out var ui))
        {
            Refresh((uid, store), (uid, ui), args.Station, refreshed);
        }

        var remotes = EntityQueryEnumerator<RemoteStoreComponent, UserInterfaceComponent>();
        while (remotes.MoveNext(out var uid, out var remote, out var ui))
        {
            if (remote.Store is { } store && TryComp<StoreComponent>(store, out var component))
                Refresh((store, component), (uid, ui), args.Station, refreshed);
        }
    }

    private void Refresh(Entity<StoreComponent> store, Entity<UserInterfaceComponent> view,
        EntityUid station, HashSet<EntityUid> refreshed)
    {
        if (refreshed.Contains(store.Owner) || TerminatingOrDeleted(store.Owner))
            return;

        foreach (var actor in _ui.GetActors((view.Owner, view.Comp), StoreUiKey.Key))
        {
            if (TerminatingOrDeleted(actor))
                continue;

            if (_station.GetOwningStation(store.Owner) != station
                || !store.Comp.FullListingsCatalog.Any(listing =>
                    listing.Conditions?.Any(condition => condition is StoreAlertLevelCondition) == true))
            {
                return;
            }

            _stores.UpdateUserInterface(actor, store.Owner, store.Comp);
            refreshed.Add(store.Owner);
            return;
        }
    }
}
