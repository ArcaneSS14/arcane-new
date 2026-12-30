// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;
using Content.Shared.Damage.Events;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.MartialArts;
using Content.Trauma.Shared.MartialArts;
using Content.Trauma.Shared.MartialArts.Components;

using Content.Shared.Weapons.Hitscan.Events; // Arcane

namespace Content.Trauma.Shared.Knowledge.Systems;

public abstract partial class SharedKnowledgeSystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] protected SharedPopupSystem _popup = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private MartialArtsSystem _martialArts = default!; // Arcane
    [Dependency] private EntityQuery<MartialArtsKnowledgeComponent> _artQuery = default!;

    private void InitializeMartialArts()
    {
        SubscribeLocalEvent<KnowledgeHolderComponent, ShotAttemptedEvent>(RelayMartialArt);
        SubscribeLocalEvent<KnowledgeHolderComponent, ComboAttackPerformedEvent>(RelayMartialArt);
        SubscribeLocalEvent<KnowledgeHolderComponent, MeleeHitEvent>(RelayActiveEvent);
        SubscribeLocalEvent<KnowledgeHolderComponent, CheckGrabOverridesEvent>(RelayMartialArt);
        SubscribeLocalEvent<KnowledgeHolderComponent, RefreshMovementSpeedModifiersEvent>(RelayMartialArt);
        SubscribeLocalEvent<KnowledgeHolderComponent, GetMeleeAttackRateEvent>(RelayActiveEvent);
        SubscribeLocalEvent<KnowledgeHolderComponent, ProjectileReflectAttemptEvent>(RelayMartialArt);
        // Arcane-Start
        SubscribeLocalEvent<KnowledgeHolderComponent, ProjectileDodgeAttemptEvent>(RelayMartialArt);
        SubscribeLocalEvent<KnowledgeHolderComponent, HitscanDodgeAttemptEvent>(RelayMartialArt);
        // Arcane-End
        SubscribeLocalEvent<KnowledgeHolderComponent, TryForceStandEvent>(RelayMartialArt);
    }

    [SubscribeLocalEvent]
    private void OnMartialArtAdded(Entity<MartialArtsKnowledgeComponent> ent, ref KnowledgeAddedEvent args)
    {
        // if you learn a martial art without one active, automatically select it
        if (args.Container.Comp.ActiveMartialArt != null)
            return;

        ChangeMartialArts(args.Container, args.Holder, ent);
    }

    [SubscribeLocalEvent]
    private void OnMartialArtRemoved(Entity<MartialArtsKnowledgeComponent> ent, ref KnowledgeRemovedEvent args)
    {
        if (args.Container.Comp.ActiveMartialArt == ent.Owner)
            ChangeMartialArts(args.Container, args.Holder, null); // disables the skill internally
    }

    [SubscribeLocalEvent]
    private void OnComboActionsEnabled(Entity<ComboActionsComponent> ent, ref KnowledgeEnabledEvent args)
    {
        var user = args.Holder;
        foreach (var (comboId, actionId) in ent.Comp.StoredComboActions)
        {
            // Arcane-Edit-Start: Actions recreated on activation must be deleted on deactivation.
            if (_actions.AddAction(user, actionId) is { } action)
            {
                _actions.SetTemporary(action, true);
                ent.Comp.ComboActions[comboId] = action;
            }
            // Arcane-Edit-End
        }
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnComboActionsDisabled(Entity<ComboActionsComponent> ent, ref KnowledgeDisabledEvent args)
    {
        var user = args.Holder;
        foreach (var action in ent.Comp.ComboActions.Values)
        {
            _actions.RemoveAction(user, action);
        }
        ent.Comp.ComboActions.Clear();
        // Arcane-Start: Discard a prepared move when the art is disabled.
        ent.Comp.QueuedPrototype = null;
        ent.Comp.QueuedAction = null;
        // Arcane-End
        Dirty(ent);
    }

    // Arcane-Start
    [SubscribeLocalEvent]
    private void OnMartialArtComboDisabled(Entity<CanPerformComboComponent> ent, ref KnowledgeDisabledEvent args)
    {
        ent.Comp.LastAttacks.Clear();
        ent.Comp.CurrentTarget = null;
        Dirty(ent);
    }
    // Arcane-End

    [SubscribeLocalEvent]
    private void OnNoGunShotAttempted(Entity<NoGunComponent> ent, ref ShotAttemptedEvent args)
    {
        _popup.PopupEntity(Loc.GetString("gun-disabled"), args.User, args.User);
        args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnInteract(Entity<KnowledgeHolderComponent> ent, ref BeforeInteractHandEvent args)
    {
        if (ent.Owner == args.Target || !HasComp<MobStateComponent>(args.Target))
            return;

        if (GetActiveMartialArt(ent) is not { } skill)
            return;

        // TODO: give this a cooldown
        var ev = new ComboAttackPerformedEvent(ent.Owner, args.Target, ent.Owner, ComboAttackType.Hug);
        RaiseLocalEvent(skill, ref ev);
    }

    [SubscribeLocalEvent]
    private void OnDamageDealt(Entity<KnowledgeHolderComponent> ent, ref DamageDealtEvent args)
    {
        // ignore healing
        if (!args.Damage.AnyPositive() ||
            // ignore things like radiation
            args.Origin == null || !args.InterruptsDoAfters ||
            // pvs can remove the brain sometimes so dont get trolled
            _timing.ApplyingState || !_timing.IsFirstTimePredicted)
            return;

        var ev = new TookDamageEvent(ent, args.Damage.GetTotal().Int());
        RelayActiveEvent(ent, ref ev);
    }

    [SubscribeLocalEvent, SubscribeNetworkEvent]
    private void OnUpdateMartialArts(KnowledgeUpdateMartialArtsEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } player ||
            GetContainer(player) is not { } ent)
            return;

        var unit = ev.Knowledge is { } id
            ? GetKnowledge(ent, id)
            : null;

        if (unit != null && !_artQuery.HasComp(unit))
            return; // no setting construction as your martial art...

        ChangeMartialArts(ent, player, unit);
    }

    public void ChangeMartialArts(Entity<KnowledgeContainerComponent> ent, EntityUid user, EntityUid? knowledgeUid)
    {
        // Arcane-Start
        if (knowledgeUid is { } candidate &&
            (!_query.TryComp(candidate, out var skill) || !_artQuery.HasComp(candidate) ||
             !ent.Comp.KnowledgeDict.ContainsValue(candidate) || IsDormantMartialArt((candidate, skill))))
            return;
        // Arcane-End

        if (ent.Comp.ActiveMartialArt == knowledgeUid)
            return; // no change

        if (ent.Comp.ActiveMartialArt is { } old)
        {
            var ev = new KnowledgeDisabledEvent(ent, user);
            RaiseLocalEvent(old, ref ev);
        }

        ent.Comp.ActiveMartialArt = knowledgeUid;
        DirtyField(ent, ent.Comp, nameof(ent.Comp.ActiveMartialArt));

        if (knowledgeUid is { } unit)
        {
            DebugTools.Assert(_artQuery.HasComp(unit),
                $"Tried to use {ToPrettyString(knowledgeUid)} as martial art for {ToPrettyString(user)}!");
            var ev = new KnowledgeEnabledEvent(ent, user);
            RaiseLocalEvent(unit, ref ev);
            _popup.PopupEntity(Loc.GetString("knowledge-martial-art-selected", ("name", Name(unit))), user, user);
        }
        else
        {
            _popup.PopupEntity(Loc.GetString("knowledge-martial-art-deselected"), user, user);
        }
        _speed.RefreshMovementSpeedModifiers(user);
    }

    // Arcane-Start
    /// <summary>
    /// Returns whether an art has an access source regardless of effective proficiency.
    /// Non-martial knowledge is not restricted.
    /// </summary>
    public bool IsMartialArtAccessAvailable(Entity<KnowledgeComponent> unit)
        => !_artQuery.TryComp(unit, out var art) || art.PermanentAccess || art.EquipmentAccess || art.ChipAccess ||
           unit.Comp.RoleBonus > 0 || unit.Comp.AntagBonus > 0;

    /// <summary>
    /// An art is dormant if it lacks an access source or its effective level is zero.
    /// </summary>
    public bool IsDormantMartialArt(Entity<KnowledgeComponent> unit)
        => _artQuery.HasComp(unit) && (unit.Comp.NetLevel == KnowledgeComponent.MinSkillLevel ||
                                      !IsMartialArtAccessAvailable(unit));

    /// <summary>
    /// Unlocks an art through explicit learning, including when it already has practice mastery.
    /// </summary>
    public bool UnlockMartialArt(Entity<KnowledgeContainerComponent> brain, Entity<KnowledgeComponent> unit)
    {
        if (!_artQuery.TryComp(unit, out var art) || art.PermanentAccess)
            return false;

        var wasDormant = IsDormantMartialArt(unit);
        art.PermanentAccess = true;
        Dirty(unit.Owner, art);
        RefreshRetainedMartialArt(brain, unit, wasDormant);
        return true;
    }

    /// <summary>
    /// Sets the learned access separately from physical or current-role grants when copying learned state.
    /// </summary>
    public void SetMartialArtPermanentAccess(Entity<KnowledgeContainerComponent> brain, Entity<KnowledgeComponent> unit, bool permanent)
    {
        if (!_artQuery.TryComp(unit, out var art) || art.PermanentAccess == permanent)
            return;

        art.PermanentAccess = permanent;
        Dirty(unit.Owner, art);
        RefreshRetainedMartialArt(brain, unit);
    }

    /// <summary>
    /// Checks learned access without counting equipment, chips or current role bonuses.
    /// </summary>
    public bool HasPermanentMartialArtAccess(EntityUid unit)
        => _artQuery.TryComp(unit, out var art) && art.PermanentAccess;

    /// <summary>
    /// Checks for tracked signed equipment contributions or projected access from equipment or chips.
    /// </summary>
    public bool HasMartialArtPhysicalSources(EntityUid unit)
        => _artQuery.TryComp(unit, out var art) &&
           (art.EquipmentSources.Count > 0 || art.EquipmentAccess || art.ChipAccess);

    /// <summary>
    /// Projects positive live chips independently of the net signed chip modifier.
    /// </summary>
    public void SetMartialArtChipAccess(Entity<KnowledgeComponent> unit, bool available)
    {
        if (!_artQuery.TryComp(unit, out var art) || art.ChipAccess == available)
            return;

        art.ChipAccess = available;
        Dirty(unit.Owner, art);
    }

    public void RefreshRetainedMartialArt(Entity<KnowledgeContainerComponent> brain, Entity<KnowledgeComponent> unit, bool wasDormant = false)
    {
        if (IsDormantMartialArt(unit))
        {
            if (brain.Comp.ActiveMartialArt != unit.Owner)
                return;

            if (brain.Comp.Holder is { } currentHolder)
                ChangeMartialArts(brain, currentHolder, null);
            else
            {
                brain.Comp.ActiveMartialArt = null;
                DirtyField(brain, brain.Comp, nameof(KnowledgeContainerComponent.ActiveMartialArt));
            }
        }
        else if (wasDormant && brain.Comp.ActiveMartialArt == null && brain.Comp.Holder is { } newHolder)
        {
            ChangeMartialArts(brain, newHolder, unit.Owner);
        }
    }
    // Arcane-End

    // Arcane-Edit-Start
    /// <summary>
    /// Returns the selected art only while the target can use its techniques.
    /// </summary>
    public EntityUid? GetActiveMartialArt(EntityUid target)
        => GetContainer(target)?.Comp.ActiveMartialArt is { } unit && _query.TryComp(unit, out var skill) &&
           _artQuery.HasComp(unit) && !IsDormantMartialArt((unit, skill))
            ? unit : null;
    // Arcane-Edit-End

    [SubscribeLocalEvent]
    private void OnComboActionClicked(Entity<MetaDataComponent> ent, ref PerformMartialArtComboEvent args)
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        var uid = args.Performer;

        // 1. Get the Knowledge entity (where the ComboActionsComponent lives)
        if (GetActiveMartialArt(uid) is not { } martialArt)
            return;

        // Arcane-Edit-Start: Validate against the prototype on both sides and the actual granted action on the server.
        if (!TryComp<ComboActionsComponent>(martialArt, out var comboActions) ||
            !comboActions.StoredComboActions.ContainsKey(args.Combo) ||
            (_net.IsServer && (!comboActions.ComboActions.TryGetValue(args.Combo, out var action) ||
                               action != args.Action.Owner)))
            return;
        // Arcane-Edit-End

        // 2. Map the Action ID to your Prototype ID
        // You can name your Action IDs to match your Combo IDs to make this easy
        comboActions.QueuedPrototype = args.Combo;
        comboActions.QueuedAction = args.Action.Owner; // Arcane

        Dirty(martialArt, comboActions);

        // Provide feedback
        // Arcane-Edit-Start
        if (_net.IsClient)
            _popup.PopupEntity(Loc.GetString("knowledge-combo-prepared", ("move", ent.Owner)), uid, uid);
        // Arcane-Edit-End

        args.Handled = true; // This starts the cooldown in the UI
    }
}

/// <summary>
/// Relayed to knowledge and the active martial art when being attacked by something.
/// </summary>
[ByRefEvent]
public record struct TookDamageEvent(EntityUid Target, int Damage);
