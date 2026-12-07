// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Medical.Common.Damage;
using Content.Medical.Common.Targeting;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Power.EntitySystems;
using Content.Shared.Actions;
using Content.Shared.Alert;
using Content.Shared.Body.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Power.Components;
using Content.Shared.Timing.Systems;
using Content.Shared.Whitelist;
using Content.Trauma.Shared.Medical.Medigun;
using Content.Trauma.Shared.Medical.Medigun.Components;
using Content.Trauma.Shared.Physics.ComplexJoint;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Trauma.Server.Medical;

public sealed partial class MedigunSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _action = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private AlertsSystem _alert = default!;
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private BloodstreamSystem _bloodstreamSystem = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;
    [Dependency] private SharedComplexJointVisualsSystem _joint = default!;

    [Dependency] private EntityQuery<BatteryComponent> _batteryQuery = default!;
    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;

    [SubscribeLocalEvent]
    private void BeamCollision(Entity<MediGunComponent> ent, ref ComplexJointCollisionEvent args)
    {
        if (args.Data.Id != ent.Comp.JointKey)
            return;

        DisableConnection(ent, args.Target);
        args.BlockNextCollisions = true;
    }

    [SubscribeLocalEvent]
    private void UpdateBeams(Entity<MediGunComponent> ent, ref ComplexJointUpdateEvent args)
    {
        // Arcane-Start
        if (HasComp<MountedMediGunComponent>(ent))
        {
            UpdateMountedBeam(ent, ref args);
            return;
        }

        // Arcane-End

        // Arcane-Edit-Start: beam checks run faster than healing ticks.
        var comp = ent.Comp;
        if (!comp.IsActive)
            return;

        var now = _timing.CurTime;
        var heal = now >= comp.NextTick;
        if (heal)
        {
            comp.NextTick = now + TimeSpan.FromSeconds(comp.Frequency);
            if (comp.UberActivated && now >= comp.UberEndTime)
                DisableUber(ent);
        }

        args.UpdatedIds.TryGetValue(comp.JointKey, out var connected);
        // Spending the last charge can deactivate the gun and clear the list synchronously.
        for (var i = comp.HealedEntities.Count - 1; i >= 0 && comp.IsActive; i--)
        {
            var target = comp.HealedEntities[i];
            if (connected?.Contains(target) == true && (!heal || MediGunHealingTick(ent, target)))
                continue;

            if (comp.IsActive)
                DisableConnection(ent, target);
        }

        if (heal && comp.IsActive && !comp.UberActivated && comp.UberPoints > comp.PointsToUber &&
            comp.ParentEntity is { } user)
            _action.AddAction(user, ref comp.UberAction, comp.UberActionId, ent.Owner);
        // Arcane-Edit-End
    }

    /// <summary>
    /// Returns false if target had failed to be healed.
    /// </summary>
    private bool MediGunHealingTick(Entity<MediGunComponent> ent, EntityUid healed)
    {
        if (TerminatingOrDeleted(healed))
            return false;

        var comp = ent.Comp;

        var mounted = HasComp<MountedMediGunComponent>(ent); // Arcane
        var batteryToWithdraw = comp.UberActivated ? comp.UberBatteryWithdraw: comp.BatteryWithdraw;
        if (!mounted && _batteryQuery.TryComp(ent.Owner, out var batteryComp) // Arcane-Edit: mounted beam pays through its mech
            && !_battery.TryUseCharge((ent.Owner, batteryComp), batteryToWithdraw))
        {
            _battery.SetCharge((ent, batteryComp), 0); // Trigger recharging & cooldown
            return false;
        }

        // Do the damage (heal)
        if (!_damageableQuery.TryComp(healed, out var damageable))
            return false;

        var healing = comp.UberActivated ? comp.UberHealing : comp.Healing;
        healing *= ent.Comp.Frequency;
        var originalDamage = mounted ? default : _damage.GetTotalDamage((healed, damageable)); // Arcane-Edit: mounted beam has no Uber meter

        _damage.ChangeDamage(
            (healed, damageable),
            healing,
            true,
            false,
            ent.Comp.ParentEntity,
            partMultiplier: 1.0f,
            targetPart: TargetBodyPart.All,
            ignoreBlockers: true,
            splitDamage: SplitDamageBehavior.SplitEnsureAll,
            canMiss: false);

        _bloodstreamSystem.TryModifyBloodLevel(healed, comp.BleedingAmountModifier);

        // Arcane-Start
        if (mounted)
            return true;
        // Arcane-End

        var afterDamage = _damage.GetTotalDamage((healed, damageable));
        var healedAmount = originalDamage - afterDamage;

        if (!comp.UberActivated)
            comp.UberPoints += healedAmount.Float();

        if (comp.ParentEntity != null)
            UpdateAlert(comp.ParentEntity.Value, ent);

        return true;
    }

    [SubscribeLocalEvent]
    private void OnToggled(Entity<MediGunComponent> ent, ref ItemToggledEvent args)
    {
        // Arcane-Start
        if (HasComp<MountedMediGunComponent>(ent))
        {
            if (!args.Activated)
                StopMountedBeam(ent);
            return;
        }

        // Arcane-End
        if (ent.Comp.ParentEntity != null)
            UpdateAlert(ent.Comp.ParentEntity.Value, ent);

        // Player should pick the target by interacting with it.
        if (args.Activated)
            return;

        // Handle disabling
        DisableAllConnections(ent, deactivate: false); // Arcane-Edit: avoid re-entrant TryDeactivate recursion on shutdown/toggle
    }

    [SubscribeLocalEvent]
    private void OnActivate(Entity<MediGunComponent> ent, ref AfterInteractEvent args)
    {
        // Arcane-Edit-Start: share connection setup with the selected mounted beam
        if (!HasComp<MountedMediGunComponent>(ent) && args.Target is { } target &&
            TryConnect(ent, args.User, target))
            args.Handled = true;
    }

    private bool TryConnect(Entity<MediGunComponent> ent, EntityUid user, EntityUid target,
        bool mounted = false, EntityUid? toggleUser = null)
    {
        var (uid, comp) = ent;
        if (target == user || _useDelay.IsDelayed(uid) || comp.HealedEntities.Count >= comp.MaxLinksAmount ||
            !_whitelist.IsWhitelistPass(comp.HealAbleWhitelist, target) || comp.HealedEntities.Contains(target))
            return false;

        if (TryComp<MediGunHealedComponent>(target, out var existing))
        {
            if (mounted || HasComp<MountedMediGunComponent>(existing.Source))
                return false;

            // boom
            _explosion.QueueExplosion(uid, "Default", 20, 3, 3.4f, 1f, 0, false, user);
            QueueDel(uid);
            return false;
        }

        if (!_toggle.TryActivate(uid, toggleUser ?? user, predicted: !mounted, showPopup: !mounted))
            return false;
        // Arcane-Edit-End

        _audio.PlayPvs(comp.SoundOnTarget, uid);

        // Medigun component
        comp.HealedEntities.Add(target);
        comp.IsActive = true;
        comp.ParentEntity = user; // Arcane-Edit: use the calling entity, including a mounted beam's mech
        comp.NextTick = _timing.CurTime + TimeSpan.FromSeconds(comp.Frequency);
        Dirty(uid, comp);

        // Joint visuals
        var sprite = comp.UberActivated ? comp.UberBeamSprite : comp.BeamSprite;
        var color = comp.UberActivated ? comp.UberLineColor : comp.DefaultLineColor;
        var visuals = new ComplexJointVisualsData(ent.Comp.JointKey, sprite, ent.Comp.MaxRange)
        {
            Color = color,
            CollisionIgnoreParent = true,
            ShouldCollide = !mounted, // Arcane: line of sight for a mount is traced from the mech.
        };
        _joint.CreateJoint(target, ent, visuals);

        // Target's component
        var mediGunned = EnsureComp<MediGunHealedComponent>(target);
        mediGunned.Source = uid;
        mediGunned.LineColor = comp.UberActivated ? comp.UberLineColor : comp.DefaultLineColor;
        Dirty(target, mediGunned);

        if (!mounted) // Arcane
            UpdateAlert(target, ent); // Arcane-Edit: keep the handheld Uber meter only
        _useDelay.TryResetDelay(uid);
        return true; // Arcane-Edit: report successful connection to both callers
    }

    private void UpdateAlert(EntityUid target, Entity<MediGunComponent> medigun)
    {
        var comp = medigun.Comp;
        var parent = Transform(medigun).ParentUid;

        if (parent != comp.ParentEntity ||
            !_toggle.IsActivated(medigun.Owner))
        {
            _alert.ClearAlert(target, "MedigunUberBattery");
            return;
        }

        var severity = (short) MathF.Round(comp.UberPoints / comp.PointsToUber * 10f);
        const short minSeverity = 0;
        const short maxSeverity = 10;
        severity = Math.Clamp(severity, minSeverity, maxSeverity);

        if (comp.UberActivated)
            severity = 11;

        _alert.ShowAlert(target, "MedigunUberBattery", severity);
    }

    [SubscribeLocalEvent]
    private void OnParentChanged(Entity<MediGunComponent> ent, ref EntParentChangedMessage args)
    {
        if (args.Transform.ParentUid == ent.Comp.ParentEntity)
            return;

        // Arcane-Start
        if (HasComp<MountedMediGunComponent>(ent))
        {
            StopMountedBeam(ent);
            return;
        }

        // Arcane-End
        if (args.OldParent != null)
            UpdateAlert(args.OldParent.Value, ent);

        // Disable our gun
        DisableAllConnections(ent);
    }

    [SubscribeLocalEvent]
    private void OnUber(EntityUid uid, MediGunComponent component, MediGunUberActivateActionEvent args) =>
        EnableUber((uid, component));

    /// <summary>
    /// Activates uber mode for this medigun and changes all visuals.
    /// </summary>
    private void EnableUber(Entity<MediGunComponent> ent)
    {
        // Arcane-Start
        if (HasComp<MountedMediGunComponent>(ent))
            return;

        // Arcane-End
        var comp = ent.Comp;

        _audio.PlayPvs(comp.SoundOnTarget, ent);
        comp.UberActivated = true;
        comp.UberEndTime = _timing.CurTime + TimeSpan.FromSeconds(comp.UberDefaultLenght);
        comp.UberPoints = 0;
        _action.RemoveAction(comp.UberAction);
        Dirty(ent);

        var visuals = EnsureComp<ComplexJointVisualsComponent>(ent);

        foreach (var (_, data) in visuals.Data)
        {
            data.Sprite = ent.Comp.UberBeamSprite;
            data.Color = ent.Comp.UberLineColor;
        }

        Dirty(ent, visuals);

        // Update beam for each target
        foreach (var healed in comp.HealedEntities)
        {
            if (!TryComp<MediGunHealedComponent>(healed, out var healComp))
                continue;

            healComp.LineColor = comp.UberLineColor;
            Dirty(healed, healComp);


        }
    }

    /// <summary>
    /// Removes all uber related values and restores normal visuals.
    /// </summary>
    private void DisableUber(Entity<MediGunComponent> ent)
    {
        var comp = ent.Comp;
        comp.UberActivated = false;
        comp.UberEndTime = TimeSpan.Zero;
        Dirty(ent);

        var visuals = EnsureComp<ComplexJointVisualsComponent>(ent);

        foreach (var (_, data) in visuals.Data)
        {
            data.Sprite = ent.Comp.BeamSprite;
            data.Color = ent.Comp.DefaultLineColor;
        }

        Dirty(ent, visuals);

        foreach (var healed in comp.HealedEntities)
        {
            if (!TryComp<MediGunHealedComponent>(healed, out var healComp))
                continue;

            healComp.LineColor = comp.DefaultLineColor;
            Dirty(healed, healComp);
        }
    }

    /// <summary>
    /// Handles removing all connections from medigun when it's disabling.
    /// Also does the full job with disabling medigun.
    /// </summary>
    private void DisableAllConnections(Entity<MediGunComponent> ent, bool deactivate = true) // Arcane-Edit: add deactivate flag
    {
        var comp = ent.Comp;
        foreach (var healed in comp.HealedEntities)
        {
            // Arcane-Edit-Start: a deleted or relinked target must not interrupt beam cleanup.
            if (!TryComp<MediGunHealedComponent>(healed, out var mediGunned) || mediGunned.Source != ent.Owner)
                continue;
            // Arcane-Edit-End

            RemComp(healed, mediGunned);
        }

        comp.HealedEntities.Clear();
        ClearJoints(ent, deactivate); // Arcane-Edit: pass deactivate flag
    }

    private void ClearJoints(Entity<MediGunComponent> ent, bool deactivate = true) // Arcane-Edit: add deactivate flag
    {
        // Arcane-Edit-Start: skip TryDeactivate when already deactivating or terminating to avoid stack overflow.
        if (deactivate && !TerminatingOrDeleted(ent))
            _toggle.TryDeactivate(ent.Owner, ent.Comp.ParentEntity);
        // Arcane-Edit-End

        _joint.ClearBeamJoints(ent.Owner, ent.Comp.JointKey);

        if (ent.Comp.ParentEntity != null)
            UpdateAlert(ent.Comp.ParentEntity.Value, ent);

        ent.Comp.IsActive = false;
        ent.Comp.ParentEntity = null;
    }

    /// <summary>
    /// Disables a connection to a specific entity. Also removes it from HealedEntities list.
    /// </summary>
    private void DisableConnection(Entity<MediGunComponent> ent, EntityUid toRemove)
    {
        // Arcane-Edit-Start: a stale beam must not detach a patient from another gun.
        if (TryComp<MediGunHealedComponent>(toRemove, out var healed) && healed.Source == ent.Owner)
            RemCompDeferred<MediGunHealedComponent>(toRemove);
        // Arcane-Edit-End
        ent.Comp.HealedEntities.Remove(toRemove);
        Dirty(ent);

        if (ent.Comp.HealedEntities.Count == 0)
            ClearJoints(ent);
        else
            _joint.ClearBeamJoints(ent.Owner, ent.Comp.JointKey, toRemove);
    }
}
