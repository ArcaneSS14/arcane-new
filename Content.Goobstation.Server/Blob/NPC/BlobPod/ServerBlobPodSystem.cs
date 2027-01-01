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
    /// <summary>
    /// Inventory slot used by a pod while attached to its host.
    /// </summary>
    public const string HeadSlot = "head";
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

    public bool Zombify(Entity<BlobPodComponent> ent, EntityUid target, bool broadcastEffects = true) // Arcane-Edit: always broadcast effects > optional broadcast effects
    {
        // Arcane-Start
        if (TerminatingOrDeleted(ent) || TerminatingOrDeleted(target) ||
            ent.Comp.ZombifiedEntityUid != null || HasComp<ZombieBlobComponent>(target))
            return false;
        // Arcane-End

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
        // Arcane-Edit-Start
        ent.Comp.IsZombifying = false;
        _audio.Stop(ent.Comp.ZombifyStingStream, ent.Comp.ZombifyStingStream);
        ent.Comp.ZombifyStingStream = null;
        if (!HasComp<HTNComponent>(ent))
            ent.Comp.ZombifyTarget = null;
        if (!TerminatingOrDeleted(ent))
            Dirty(ent);

        if (args.Handled)
            return;

        args.Handled = true;

        if (args.Cancelled || args.Target is not { } target || !CanZombifyCorpse(ent, target))
            return;

        if (Zombify(ent, target))
            ent.Comp.ZombifyTarget = null;
        // Arcane-Edit-End
    }

    // Arcane-Start
    private bool CanZombifyCorpse(Entity<BlobPodComponent> ent, EntityUid target)
    {
        return !TerminatingOrDeleted(ent) && !TerminatingOrDeleted(target) &&
               ent.Comp.ZombifiedEntityUid == null &&
               HasComp<HumanoidProfileComponent>(target) &&
               !_mobs.IsAlive(target) && !HasComp<ZombieBlobComponent>(target);
    }
    // Arcane-End

    // Arcane-Edit-Start
    public override bool NpcStartZombify(Entity<BlobPodComponent> ent, EntityUid target)
        => StartZombify(ent, target);

    /// <summary>
    /// Attempts to start turning a valid corpse into a blob zombie.
    /// </summary>
    /// <returns>Whether zombification was started.</returns>
    public bool StartZombify(Entity<BlobPodComponent> ent, EntityUid target)
    {
        if (ent.Comp.IsZombifying || !CanZombifyCorpse(ent, target) || !_blocker.CanInteract(ent, target))
            return false;

        var ev = new BlobPodZombifyDoAfterEvent();
        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.ZombifyDelay, ev, ent, target: target)
        {
            BreakOnMove = true,
            DistanceThreshold = 2f,
            NeedHand = false,
            MultiplyDelay = false
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        // Instant DoAfters may already have raised the completion event.
        if (ev.Handled)
        {
            if (HasComp<HTNComponent>(ent))
                ent.Comp.ZombifyTarget = target;
            return true;
        }

        ent.Comp.ZombifyTarget = target;
        ent.Comp.IsZombifying = true;
        Dirty(ent);

        _popup.PopupEntity(Loc.GetString("blob-mob-zombify-second-start", ("pod", ent)), target, target,
            Content.Shared.Popups.PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("blob-mob-zombify-third-start", ("pod", ent), ("target", target)), target,
            Filter.PvsExcept(target), true, Content.Shared.Popups.PopupType.LargeCaution);

        ent.Comp.ZombifyStingStream = _audio.PlayPvs(ent.Comp.ZombifySoundPath, target);
        return true;
    }
    // Arcane-Edit-End
}
