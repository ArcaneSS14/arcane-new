using System.Numerics;
using Content.Goobstation.Shared.Weapons.DelayedKnockdown;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Toggleable;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Trauma.Shared.Physics.ComplexJoint;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Arcane.Shared.Weapons.Ranged;

/// <summary>
/// Joins the native projectile, embed, battery, status and delayed-knockdown contracts.
/// </summary>
public sealed partial class LinkedStaminaGunSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedComplexJointVisualsSystem _wire = default!;
    [Dependency] private MovementModStatusSystem _movement = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private DelayedKnockdownOnHitSystem _delayed = default!;

    private const string WireId = "electrode";
    private const string RetractWireId = "electrode-retract";

    [SubscribeLocalEvent]
    private void OnGunStartup(Entity<LinkedStaminaGunComponent> gun, ref ComponentStartup args)
    {
        if (_net.IsServer)
            _appearance.SetData(gun.Owner, ToggleableVisuals.Enabled, true);
    }

    [SubscribeLocalEvent]
    private void OnShootAttempt(Entity<LinkedStaminaGunComponent> gun, ref ShotAttemptedEvent args)
    {
        // Reject before the native fire clock is advanced, including while the cartridge is returning.
        if (gun.Comp.Electrode != null || IsRetracting(gun.Owner))
            args.Cancel();
    }

    private bool IsRetracting(EntityUid gun)
    {
        if (!TryComp<ComplexJointVisualsComponent>(gun, out var beams) ||
            !beams.Data.TryGetValue(GetNetEntity(gun), out var returning) || returning.Id != RetractWireId)
            return false;

        // The replicated animation deadline, not periodic server cleanup, decides when another shot is possible.
        return returning.CreationTime is not { } start || returning.Duration is not { } duration ||
               duration <= TimeSpan.Zero || _timing.CurTime - start < duration;
    }

    [SubscribeLocalEvent]
    private void OnUse(Entity<LinkedStaminaGunComponent> gun, ref UseInHandEvent args)
    {
        if (args.Handled || gun.Comp.Electrode is not { } electrode || !_hands.IsHolding(args.User, gun.Owner))
            return;

        args.Handled = true;
        if (_net.IsServer)
            Disconnect(electrode);
    }

    [SubscribeLocalEvent]
    private void OnInserted(Entity<LinkedStaminaGunComponent> gun, ref EntGotInsertedIntoContainerMessage args)
    {
        if (_net.IsServer)
            ClearIfHidden(gun);
    }

    [SubscribeLocalEvent]
    private void OnGunShutdown(Entity<LinkedStaminaGunComponent> gun, ref ComponentShutdown args)
    {
        if (_net.IsClient)
            return;

        if (!TerminatingOrDeleted(gun))
        {
            _wire.ClearBeamJoints(gun.Owner, RetractWireId);
            _appearance.SetData(gun.Owner, ToggleableVisuals.Enabled, true);
        }
        if (gun.Comp.Electrode is { } electrode)
            Disconnect(electrode, showRetraction: false);
    }

    [SubscribeLocalEvent]
    private void OnShot(Entity<LinkedElectrodeComponent> ent, ref ProjectileShotEvent args)
    {
        if (_net.IsClient)
            return;

        if (!TryComp<ProjectileComponent>(ent, out var projectile) ||
            projectile.Shooter is not { } user || projectile.Weapon is not { } gun ||
            !TryComp<LinkedStaminaGunComponent>(gun, out var settings) || settings.Electrode != null || IsRetracting(gun) ||
            !TryComp<GunComponent>(gun, out var fired) || !_hands.IsHolding(user, gun) ||
            !float.IsFinite(settings.Range) || settings.Range <= 0 ||
            !float.IsFinite(fired.ProjectileSpeedModified) || fired.ProjectileSpeedModified <= 0)
        {
            QueueDel(ent);
            return;
        }

        settings.Electrode = ent.Owner;
        ent.Comp.User = user;
        ent.Comp.Gun = gun;
        ent.Comp.FlightSpeed = fired.ProjectileSpeedModified;
        Dirty(gun, settings);
        _appearance.SetData(gun, ToggleableVisuals.Enabled, false);
        // The lead's range follows the live item and projectile, not the time elapsed since firing.
        SetWire(gun, ent.Owner, settings.Wire, settings.Range);
    }

    [SubscribeLocalEvent]
    private void OnEmbed(Entity<LinkedElectrodeComponent> ent, ref ProjectileEmbedEvent args)
    {
        if (_net.IsClient)
            return;

        var target = args.Embedded;
        if (ent.Comp.Target != null)
            return;

        if (ent.Comp.Gun is not { } gun || ent.Comp.User is not { } user || user == target ||
            args.Shooter != user || args.Weapon != gun || !TryComp<LinkedStaminaGunComponent>(gun, out var settings) ||
            settings.Electrode != ent.Owner || !HasComp<StaminaComponent>(target) ||
            !InReach(gun, target, settings.Range) ||
            _battery.GetCharge(gun).Charge <= 0 || !ValidPeriod(settings))
        {
            Disconnect((ent.Owner, ent.Comp));
            return;
        }

        ent.Comp.Target = target;
        ent.Comp.ConnectedAt = _timing.CurTime;
        ent.Comp.NextTick = ent.Comp.ConnectedAt + settings.Interval;
        // The end stays on the embedded projectile, including the point-of-impact offset.
        SetWire(gun, ent.Owner, settings.EnergizedWire ?? settings.Wire, settings.Range);
        ApplySlow(target, ent.Comp, settings);
        ShowLinkedAlert(target);
        if (settings.ShockSound is { } shockSound)
            ent.Comp.ShockAudio = _audio.PlayPvs(shockSound, target, shockSound.Params.WithLoop(true))?.Entity;
    }

    private static bool ValidPeriod(LinkedStaminaGunComponent settings) =>
        settings.Interval > TimeSpan.Zero && settings.Interval <= TimeSpan.FromMinutes(1) &&
        float.IsFinite(settings.ChargeFractionPerTick) && settings.ChargeFractionPerTick is > 0 and <= 1;

    private bool HasLinkedContact(EntityUid target, EntProtoId? effect = null)
    {
        if (!TryComp<EmbeddedContainerComponent>(target, out var entries))
            return false;

        foreach (var electrode in entries.EmbeddedObjects)
        {
            if (TerminatingOrDeleted(electrode) ||
                !TryComp<LinkedElectrodeComponent>(electrode, out var active) ||
                active.Target != target || active.Gun == null)
                continue;

            if (effect == null || active.AppliedSlow == effect || active.AppliedHold == effect)
                return true;
        }

        return false;
    }

    private bool IsExposed(EntityUid gun, out EntityUid? holder)
    {
        return _hands.IsHeld(gun, out holder)
            ? !_containers.IsEntityOrParentInContainer(holder.Value)
            : !_containers.IsEntityOrParentInContainer(gun);
    }

    private bool ClearIfHidden(Entity<LinkedStaminaGunComponent> gun)
    {
        if (IsExposed(gun.Owner, out _))
            return false;

        _wire.ClearBeamJoints(gun.Owner, RetractWireId);
        if (gun.Comp.Electrode is { } electrode)
            Disconnect(electrode, showRetraction: false);
        _appearance.SetData(gun.Owner, ToggleableVisuals.Enabled, true);
        return true;
    }

    private bool InReach(EntityUid gun, EntityUid target, float range) =>
        IsExposed(gun, out var holder) && !_containers.IsEntityInContainer(target) &&
        _interaction.InRangeUnobstructed(_transform.GetMapCoordinates(gun), _transform.GetMapCoordinates(target),
            range, CollisionGroup.InteractImpassable, entity => entity == gun || entity == target || entity == holder);

    private bool InFlightRange(EntityUid gun, EntityUid electrode, float range)
    {
        if (!float.IsFinite(range) || range <= 0f || !IsExposed(gun, out _))
            return false;

        var origin = _transform.GetMapCoordinates(gun);
        return origin.MapId != MapId.Nullspace && origin.InRange(_transform.GetMapCoordinates(electrode), range);
    }

    private void SetWire(EntityUid gun, EntityUid electrode, SpriteSpecifier sprite, float maxRange) =>
        _wire.CreateJoint(electrode, gun, new ComplexJointVisualsData(WireId, sprite, maxRange)
        {
            ShouldCollide = false,
            ClipToMaxRange = true,
        });

    [SubscribeLocalEvent]
    private void OnBeamUpdate(Entity<LinkedStaminaGunComponent> gun, ref ComplexJointUpdateEvent args)
    {
        if (_net.IsClient || ClearIfHidden(gun))
            return;

        if (gun.Comp.Electrode is not { } electrode)
        {
            if (!args.UpdatedIds.TryGetValue(RetractWireId, out var returning) || !returning.Contains(gun.Owner))
            {
                _wire.ClearBeamJoints(gun.Owner, RetractWireId);
                _appearance.SetData(gun.Owner, ToggleableVisuals.Enabled, true);
            }
            return;
        }

        if (args.UpdatedIds.TryGetValue(WireId, out var connected) && connected.Contains(electrode))
            return;

        // Native beam range cleanup can run before the next flight or powered-contact check.
        var missed = TryComp<LinkedElectrodeComponent>(electrode, out var contact) && contact.Target == null;
        Disconnect(electrode, showSparks: missed);
    }

    private void ShowRetraction(Entity<LinkedElectrodeComponent> ent, bool showSparks)
    {
        if (ent.Comp.Gun is not { } gun ||
            TerminatingOrDeleted(ent.Owner) || TerminatingOrDeleted(gun) ||
            !TryComp<LinkedStaminaGunComponent>(gun, out var settings) || settings.Electrode != ent.Owner ||
            !IsExposed(gun, out _) || !float.IsFinite(ent.Comp.FlightSpeed) || ent.Comp.FlightSpeed <= 0)
            return;

        var origin = _transform.GetMapCoordinates(gun);
        var end = _transform.GetMapCoordinates(ent);
        var delta = end.Position - origin.Position;
        var length = delta.Length();
        // Use the same endpoint limit as the active visual, including a miss past maximum range.
        var maxLength = settings.Range;
        if (origin.MapId == MapId.Nullspace || origin.MapId != end.MapId ||
            !float.IsFinite(length) || length <= 0.01f || !float.IsFinite(maxLength) || maxLength <= 0.01f)
            return;

        // Snapshot the endpoint in its mover's coordinates. The native beam owns the visual lifetime.
        var coordinates = _transform.GetMoverCoordinates(ent.Owner);
        var actualEnd = coordinates;
        if (length > maxLength)
        {
            coordinates = _transform.ToCoordinates(coordinates.EntityId,
                origin.Offset(delta * (maxLength / length)));
            length = maxLength;
        }

        var seconds = (double) length / ent.Comp.FlightSpeed;
        if (!double.IsFinite(seconds) || seconds >= TimeSpan.MaxValue.TotalSeconds)
            return;

        var duration = TimeSpan.FromSeconds(seconds);
        if (duration <= TimeSpan.Zero)
            return;

        _wire.CreateJoint(gun, gun, new ComplexJointVisualsData(RetractWireId, settings.Wire, maxLength)
        {
            ShouldCollide = false,
            Duration = duration,
            RetractFrom = GetNetCoordinates(coordinates),
            RetractTip = settings.RetractTip,
            RetractTipColor = settings.RetractTipColor,
        });
        if (showSparks && settings.MissEffect is { } effect)
            Spawn(effect, actualEnd);
    }

    [SubscribeLocalEvent]
    private void OnDetach(Entity<LinkedElectrodeComponent> ent, ref EmbedDetachEvent args)
    {
        if (_net.IsServer)
            Disconnect((ent.Owner, ent.Comp));
    }

    [SubscribeLocalEvent]
    private void OnRemoved(Entity<LinkedElectrodeComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_net.IsServer)
            Release(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_net.IsClient)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<LinkedElectrodeComponent>();
        while (query.MoveNext(out var uid, out var contact))
        {
            if (contact.Target is not { } target)
            {
                // Check the physical lead every simulation update while it is in flight.
                if (contact.Gun is { } flyingGun &&
                    (TerminatingOrDeleted(uid) || TerminatingOrDeleted(flyingGun) ||
                     !TryComp<LinkedStaminaGunComponent>(flyingGun, out var flightSettings) ||
                     flightSettings.Electrode != uid || !HasComp<ProjectileComponent>(uid) ||
                     !InFlightRange(flyingGun, uid, flightSettings.Range)))
                    Disconnect((uid, contact), showSparks: true);

                continue;
            }

            if (now < contact.NextTick)
                continue;

            if (contact.Gun is not { } gun ||
                TerminatingOrDeleted(uid) || TerminatingOrDeleted(target) || TerminatingOrDeleted(gun) ||
                !TryComp<LinkedStaminaGunComponent>(gun, out var settings) || settings.Electrode != uid ||
                !HasComp<StaminaComponent>(target) || !TryComp<EmbeddableProjectileComponent>(uid, out var embedded) ||
                embedded.EmbeddedIntoUid != target || !InReach(gun, target, settings.Range))
            {
                Disconnect((uid, contact));
                continue;
            }

            var charge = _battery.GetCharge(gun);
            var cost = charge.MaxCharge * settings.ChargeFractionPerTick;
            if (!float.IsFinite(cost) || cost <= 0 || !_battery.TryUseCharge(gun, cost))
            {
                Disconnect((uid, contact));
                continue;
            }

            // At most one pulse per update; do not dump a backlog of damage after a server stall.
            contact.NextTick = now + settings.Interval;
            // Preserve a living source for reflection and attribution without tying the contact to its lifetime.
            EntityUid? source = contact.User is { } user && !TerminatingOrDeleted(user) ? user : null;
            _stamina.TakeStaminaDamage(target, settings.StaminaPerTick, source: source, with: gun, visual: false);
            ApplySlow(target, contact, settings);
            UpdateFall(target, contact, settings, now);
            if (_battery.GetCharge(gun).Charge <= 0)
                Disconnect((uid, contact));
        }
    }

    private void ApplySlow(EntityUid target, LinkedElectrodeComponent contact, LinkedStaminaGunComponent settings)
    {
        var resistance = _stamina.GetStaminaResistanceMultiplier(target);
        var slow = settings.Slowdown * Math.Clamp(resistance, 0f, 1f);
        var modifier = float.IsFinite(slow) ? 1f - Math.Clamp(slow, 0f, 1f) : 1f;
        if (modifier >= 1f || !_status.CanAddStatusEffect(target, settings.SlowStatus))
        {
            ClearTargetEffect(target, ref contact.AppliedSlow);
            return;
        }

        if (contact.AppliedSlow != settings.SlowStatus)
            ClearTargetEffect(target, ref contact.AppliedSlow);

        if (_movement.TryUpdateMovementSpeedModDuration(target, settings.SlowStatus, settings.Interval * 2, modifier))
            contact.AppliedSlow = settings.SlowStatus;
    }

    private void UpdateFall(EntityUid target, LinkedElectrodeComponent contact, LinkedStaminaGunComponent settings, TimeSpan now)
    {
        var elapsed = now - contact.ConnectedAt;
        if (elapsed < settings.FallDelay ||
            !_delayed.TryGetKnockdownTimings(target, settings.FallDelay, settings.FallDuration, 0.5f,
                out var delay, out var duration))
        {
            ClearHold(target, contact);
            return;
        }

        contact.FirstFallDelay ??= delay;
        if (!contact.DroppedTarget && elapsed < contact.FirstFallDelay.Value)
            return;

        // The native API requires positive time for a fall. One simulation tick leaves no whole pulse of tail.
        var nativeDuration = duration > TimeSpan.Zero ? duration : _timing.TickPeriod;
        if (contact.DroppedTarget && HasComp<CrawlerComponent>(target) && TryComp<KnockedDownComponent>(target, out var down))
        {
            // Refresh the native timer only; do not issue a second fall, item drop or standalone stun.
            TimeSpan? time = nativeDuration;
            var autoStand = true;
            var drop = false;
            if (!_stun.CanKnockdown(target, ref time, ref autoStand, ref drop) || time is not { } finite)
            {
                ClearHold(target, contact);
                return;
            }
            _stun.RefreshKnockdownTime((target, down), finite);
        }
        else if (!_stun.TryKnockdown(target, nativeDuration, refresh: true, drop: !contact.DroppedTarget))
        {
            ClearHold(target, contact);
            return;
        }

        contact.DroppedTarget = true;
        // A very short armor-adjusted tail must not permit standing between two powered pulses.
        // Only this temporary hold is cleared on disconnect; leave the last native expiry untouched.
        if (HasComp<CrawlerComponent>(target) && TryComp<KnockedDownComponent>(target, out var current) &&
            current.NextUpdate - now < settings.Interval &&
            _status.TryUpdateStatusEffectDuration(target, settings.HoldStatus, settings.Interval * 2))
            contact.AppliedHold = settings.HoldStatus;
    }

    private void ClearHold(EntityUid target, LinkedElectrodeComponent contact) =>
        ClearTargetEffect(target, ref contact.AppliedHold);

    private void ClearTargetEffect(EntityUid target, ref EntProtoId? applied)
    {
        if (applied is not { } effect)
            return;

        applied = null;
        // Statuses are target-wide; release only the departing contact's contribution.
        if (!HasLinkedContact(target, effect))
            _status.TryRemoveStatusEffect(target, effect);
    }

    private void Disconnect(Entity<LinkedElectrodeComponent?> ent, bool showRetraction = true, bool showSparks = false)
    {
        if (Resolve(ent, ref ent.Comp, false))
        {
            if (showRetraction)
                ShowRetraction((ent.Owner, ent.Comp), showSparks);
            Release((ent.Owner, ent.Comp));
        }

        if (!TerminatingOrDeleted(ent.Owner))
            QueueDel(ent.Owner);
    }

    private void Release(Entity<LinkedElectrodeComponent> ent)
    {
        ent.Comp.ShockAudio = _audio.Stop(ent.Comp.ShockAudio);
        if (ent.Comp.Gun is not { } gun)
            return;

        ent.Comp.Gun = null;
        if (ent.Comp.Target is { } target && !TerminatingOrDeleted(target))
        {
            ClearTargetEffect(target, ref ent.Comp.AppliedSlow);
            ClearHold(target, ent.Comp);
            if (!HasLinkedContact(target))
                _alerts.ClearAlert(target, LinkedAlert);
        }
        ent.Comp.Target = null;

        if (TerminatingOrDeleted(gun) || !TryComp<LinkedStaminaGunComponent>(gun, out var settings) ||
            settings.Electrode != ent.Owner)
            return;

        settings.Electrode = null;
        Dirty(gun, settings);
        _wire.ClearBeamJoints(gun, WireId, ent.Owner);

        // A self-keyed return beam owns the visual until its native expiry.
        if (!IsRetracting(gun))
            _appearance.SetData(gun, ToggleableVisuals.Enabled, true);
    }
}
