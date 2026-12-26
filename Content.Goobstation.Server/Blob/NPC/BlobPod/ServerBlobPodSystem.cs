// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Blob.Components;
using Content.Goobstation.Shared.Blob.NPC.BlobPod;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Trauma.Common.CollectiveMind;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;

// Arcane-Start
using Content.Goobstation.Common.Blob;
using Content.Goobstation.Shared.Blob;
using Content.Medical.Common.Body;
using Content.Medical.Shared.Body;
using Content.Shared.NPC.Systems;
using Content.Shared.Station.Components;
using Content.Shared.Station.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
// Arcane-End

namespace Content.Goobstation.Server.Blob.NPC.BlobPod;

public sealed partial class ServerBlobPodSystem : BlobPodSystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    // Arcane-Start
    [Dependency] private BlobFactorySystem _factory = default!;
    [Dependency] private BodyPartSystem _parts = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private StationSystem _station = default!;

    private const string HeadSlot = "head";
    // Arcane-End

    [SubscribeLocalEvent]
    private void OnBeforeDamageChanged(Entity<BlobPodComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (ent.Comp.ZombifiedEntityUid is not { } zombie || TerminatingOrDeleted(zombie))
            return;

        // relay damage
        args.Cancelled = true;
        _damage.ChangeDamage(zombie, args.Damage, origin: args.Origin);
    }

    [SubscribeLocalEvent]
    private void OnUnequip(Entity<BlobPodComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (args.Container.ID != HeadSlot) // Arcane-Edit: literal > shared head slot
            return;

        var target = args.Container.Owner;
        if (!HasComp<HumanoidProfileComponent>(target))
            return;

        if (!TryComp<ZombieBlobComponent>(target, out var zombieBlob))
            return;

        if (TryComp<CollectiveMindComponent>(target, out var mind))
            mind.Channels.Remove(zombieBlob.CollectiveMindAdded);

        RemCompDeferred(target, zombieBlob);
    }

    // Arcane-Start
    /// <summary>
    /// Selects the same representative core for takeover appearance and pod chemistry.
    /// </summary>
    public Entity<BlobCoreComponent>? FindWinningCore(EntityUid grid, IReadOnlySet<EntityUid> winningCores)
    {
        Entity<BlobCoreComponent>? winningCore = null;
        foreach (var uid in winningCores)
        {
            if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) ||
                !TryComp<BlobCoreComponent>(uid, out var comp) || Transform(uid).GridUid != grid)
                continue;

            if (winningCore is not { } selected || uid.Id < selected.Owner.Id)
                winningCore = (uid, comp);
        }
        return winningCore;
    }

    /// <summary>
    /// Converts eligible occupants of the winning grid synchronously after the caller commits victory.
    /// </summary>
    public void ConvertStationOccupants(EntityUid grid, IReadOnlySet<EntityUid> winningCores, Func<EntityCoordinates, bool> isMarkedTile)
    {
        if (TerminatingOrDeleted(grid) ||
            !HasComp<MapGridComponent>(grid) ||
            _station.GetOwningStation(grid) is not { } station ||
            TerminatingOrDeleted(station) || !TryComp<StationDataComponent>(station, out var stationData) ||
            !stationData.OwnedGrids.Contains(grid))
            return;

        var winningCore = FindWinningCore(grid, winningCores);
        if (winningCore is not { } core)
            return;

        // Snapshot potential targets before any conversion events mutate entity/component membership.
        var occupants = new List<EntityUid>();
        var query = EntityQueryEnumerator<HumanoidProfileComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                occupants.Add(uid);
        }

        foreach (var target in occupants)
        {
            if (TerminatingOrDeleted(core) || EntityManager.IsQueuedForDeletion(core) || Transform(core).GridUid != grid)
                break;

            if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
                !TryComp(target, out TransformComponent? xform) || xform.GridUid != grid ||
                !HasComp<HumanoidProfileComponent>(target) || !_mobs.IsAlive(target) ||
                HasComp<BlobCarrierComponent>(target) ||
                HasComp<BlobMobComponent>(target) ||
                HasComp<ZombieBlobComponent>(target) ||
                _factions.IsMember(target, ServerZombieBlobSystem.BlobFaction) ||
                !_inventory.HasSlot(target, HeadSlot) ||
                _parts.FindBodyPart(target, BodyPartType.Head) == null ||
                !isMarkedTile(xform.Coordinates))
                continue;

            _inventory.TryGetSlotEntity(target, HeadSlot, out var helmet);
            if (HasComp<BlobMobComponent>(helmet))
                continue;

            var coords = xform.Coordinates;
            EntityUid? pod = null;
            var converted = false;
            try
            {
                var spawned = SpawnAtPosition(BlobFactoryComponent.DefaultPod, coords);
                pod = spawned;
                if (!TryComp<BlobPodComponent>(spawned, out var spore) ||
                    !_inventory.CanEquipWithoutActor(target, spawned, HeadSlot, out _, assumeEmpty: true) ||
                    TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
                    xform.GridUid != grid || xform.Coordinates != coords || !_mobs.IsAlive(target) ||
                    HasComp<ZombieBlobComponent>(target))
                    continue;

                _factory.InitializePod((spawned, spore), core);
                converted = Zombify((spawned, spore), target, broadcastEffects: false);
            }
            catch (Exception e)
            {
                Log.Error($"Blob victory conversion failed for {target}: {e}");
            }
            finally
            {
                // A failed attempt must not leave an independently roaming pod.
                if (!converted && pod is { } failed && !TerminatingOrDeleted(failed))
                    Del(failed);
            }
        }
    }
    // Arcane-End

    public bool Zombify(Entity<BlobPodComponent> ent, EntityUid target, bool broadcastEffects = true) // Arcane-Edit: always broadcast effects > optional broadcast effects
    {
        _inventory.TryGetSlotEntity(target, HeadSlot, out var headItem); // Arcane-Edit: literal > shared head slot
        if (HasComp<BlobMobComponent>(headItem))
            return false;

        // Arcane-Edit-Start
        _inventory.TryUnequip(target, HeadSlot, true, true);
        var equipped = _inventory.TryEquip(target, ent, HeadSlot, true, true);
        // Arcane-Edit-End

        if (!equipped)
            return false;

        _popup.PopupEntity(Loc.GetString("blob-mob-zombify-second-end", ("pod", ent.Owner)),
            target,
            target,
            Content.Shared.Popups.PopupType.LargeCaution);
        // Arcane-Edit-Start: Avoid broadcasting one conversion effect per occupant on victory.
        if (broadcastEffects)
        {
            _popup.PopupEntity(
                Loc.GetString("blob-mob-zombify-third-end", ("pod", ent.Owner), ("target", target)),
                target,
                Filter.PvsExcept(target),
                true,
                Content.Shared.Popups.PopupType.LargeCaution);
        }
        // Arcane-Edit-End

        RemComp<CombatModeComponent>(ent);
        RemComp<HTNComponent>(ent);
        RemComp<UnremoveableComponent>(ent);

        if (broadcastEffects) // Arcane
            _audio.PlayPvs(ent.Comp.ZombifyFinishSoundPath, ent); // Arcane-Edit: unconditional > suppress victory sound fanout

        var rejEv = new RejuvenateEvent();
        RaiseLocalEvent(target, rejEv);

        ent.Comp.ZombifiedEntityUid = target;
        Dirty(ent); // Arcane

        var zombieBlob = EnsureComp<ZombieBlobComponent>(target);
        EnsureComp<CollectiveMindComponent>(target).Channels.Add(ent.Comp.CollectiveMind);
        zombieBlob.CollectiveMindAdded = ent.Comp.CollectiveMind;
        zombieBlob.BlobPodUid = ent;
        Dirty(target, zombieBlob); // Arcane
        if (HasComp<ActorComponent>(ent))
        {
            _npc.SleepNPC(target);
            _mover.SetRelay(ent, target);
        }

        return true;
    }

    [SubscribeLocalEvent]
    private void OnZombify(Entity<BlobPodComponent> ent, ref BlobPodZombifyDoAfterEvent args)
    {
        ent.Comp.IsZombifying = false;
        if (args.Handled || args.Target is not { } target)
        {
            _audio.Stop(ent.Comp.ZombifyStingStream, ent.Comp.ZombifyStingStream);
            ent.Comp.ZombifyStingStream = null;
            return;
        }

        if (args.Cancelled)
            return;

        Zombify(ent, target);
    }

    public override bool NpcStartZombify(Entity<BlobPodComponent> ent, EntityUid target)
    {
        if (!HasComp<HumanoidProfileComponent>(target))
            return false;
        if (_mobs.IsAlive(target))
            return false;
        if (!_blocker.CanInteract(ent, target))
            return false;

        StartZombify(ent, target);
        return true;
    }

    public void StartZombify(Entity<BlobPodComponent> ent, EntityUid target)
    {
        ent.Comp.ZombifyTarget = target;
        Dirty(ent);

        _popup.PopupEntity(Loc.GetString("blob-mob-zombify-second-start", ("pod", ent)), target, target,
            Content.Shared.Popups.PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("blob-mob-zombify-third-start", ("pod", ent), ("target", target)), target,
            Filter.PvsExcept(target), true, Content.Shared.Popups.PopupType.LargeCaution);

        ent.Comp.ZombifyStingStream = _audio.PlayPvs(ent.Comp.ZombifySoundPath, target);
        ent.Comp.IsZombifying = true;

        var ev = new BlobPodZombifyDoAfterEvent();
        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.ZombifyDelay, ev, ent, target: target)
        {
            BreakOnMove = true,
            DistanceThreshold = 2f,
            NeedHand = false,
            MultiplyDelay = false
        };

        _doAfter.TryStartDoAfter(args);
    }
}
