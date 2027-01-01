// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Magic;
using Content.Goobstation.Shared.Possession;
using Content.Goobstation.Shared.Religion.Nullrod;
using Content.Server.Polymorph.Components;
using Content.Server.Polymorph.Systems;
using Content.Shared.Administration.Logs;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Coordinates;
using Content.Shared.Database;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;

namespace Content.Goobstation.Server.Possession;

public sealed partial class PossessionSystem : SharedPossessionSystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ISharedAdminLogManager _admin = default!;
    [Dependency] private PolymorphSystem _polymorph = default!;
    [Dependency] private FollowerSystem _follower = default!;
    [Dependency] private PacificationSystem _pacification = default!; // Arcane

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PossessedComponent, EndPossessionEarlyEvent>(OnEarlyEnd);
        SubscribeLocalEvent<PolymorphedEntityComponent, BeforeMindPossessEvent>(OnPossessPolymorph);
    }

    // Arcane-Start: Restore the possession deadline from the previous Arcane implementation.
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<PossessedComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_timing.CurTime >= comp.PossessionEndTime)
                RemCompDeferred(uid, comp);
        }
    }
    // Arcane-End

    private void OnEarlyEnd(EntityUid uid, PossessedComponent comp, ref EndPossessionEarlyEvent args)
    {
        if (args.Handled)
            return;

        /* // Arcane-Edit-Start
        // if polymorphed, undo
        _polymorph.Revert(uid);
        */ // Arcane-Edit-End
        RemCompDeferred(uid, comp);

        args.Handled = true;
    }

    protected override void PossessionEnded(Entity<PossessedComponent> possessed)
    {
        // Arcane-Edit-Start: Revert the possessor's shadow, not the possessed victim.
        var possessorBody = possessed.Comp.PossessorOriginalEntity;
        var possessorMind = possessed.Comp.PossessorMindId;
        var victimBody = possessed.Comp.OriginalEntity;
        var canRestoreBody = !TerminatingOrDeleted(possessorBody) && _mind.GetMind(possessorBody) == null;
        if (canRestoreBody && possessed.Comp.PossessorPolymorph is { } shadow && !TerminatingOrDeleted(shadow) &&
            _polymorph.GetPolymorphParent(shadow) == possessorBody &&
            (_mind.GetMind(shadow) is not { } shadowMind || shadowMind == possessorMind))
            _polymorph.Revert(shadow);
        // Arcane-Edit-End

        // Remove associated components.
        _pacification.ReleasePossessionPacification(possessed.Comp.OriginalEntity); // Arcane-Edit: Remove Pacified when !WasPacified > release only the possession effect

        var ev = new UnholyStatusChangedEvent(possessed, possessed, false);
        RaiseLocalEvent(possessed, ref ev);

        // Arcane-Edit-Start: Only return minds still held by this possession, never evict a third occupant.
        var restoredPossessor = false;
        if (!TerminatingOrDeleted(possessorMind) && TryComp<MindComponent>(possessorMind, out var devilMind) &&
            devilMind.OwnedEntity == victimBody)
        {
            var destination = !TerminatingOrDeleted(possessorBody) && _mind.GetMind(possessorBody) == null
                ? possessorBody : (EntityUid?) null;
            if (destination != null)
                UpdateFollowersToNewEntity(possessed.Owner, destination.Value);
            _mind.TransferTo(possessorMind, destination, mind: devilMind);
            restoredPossessor = destination != null && devilMind.OwnedEntity == destination;
        }

        // External mind transfers can bypass the spell's possession check. Do not leave a displaced victim in the dummy.
        if (!TerminatingOrDeleted(possessed.Comp.OriginalMindId) &&
            TryComp<MindComponent>(possessed.Comp.OriginalMindId, out var originalMind) &&
            originalMind.OwnedEntity is { } parked && possessed.Comp.PossessedContainer.Contains(parked))
        {
            var destination = !TerminatingOrDeleted(victimBody) && _mind.GetMind(victimBody) == null
                ? victimBody : (EntityUid?) null;
            _mind.TransferTo(possessed.Comp.OriginalMindId, destination, mind: originalMind);
        }
        // Arcane-Edit-End

        MapCoordinates? coordinates = null;
        if (!TerminatingOrDeleted(possessed.Comp.OriginalEntity))
            coordinates = _transform.ToMapCoordinates(possessed.Comp.OriginalEntity.ToCoordinates());

        // Teleport to the entity, kinda like you're popping out of their head!
        if (restoredPossessor && !TerminatingOrDeleted(possessed.Comp.PossessorOriginalEntity) && coordinates is not null) // Arcane-Edit: Do not teleport an unrelated occupant of the original body.
            _transform.SetMapCoordinates(possessed.Comp.PossessorOriginalEntity, coordinates.Value);

        _container.CleanContainer(possessed.Comp.PossessedContainer);
    }

    /// <summary>
    /// Attempts to temporarily possess a target.
    /// </summary>
    /// <param name="possessed">The entity being possessed.</param>
    /// <param name="possessor">The entity possessing the previous entity.</param>
    /// <param name="possessionDuration">How long does the possession last in seconds.</param>
    /// <param name="pacifyPossessed">Should the possessor be pacified while inside the possessed body?</param>
    /// <param name="doesMindshieldBlock">Does having a mindshield block being possessed?</param>
    /// <param name="doesChaplainBlock">Is the chaplain immune to this possession?</param>
    /// <param name="HideActions">Should all actions be hidden during?</param>
    public bool TryPossessTarget(EntityUid possessed, EntityUid possessor, TimeSpan possessionDuration, bool pacifyPossessed, bool doesMindshieldBlock = false, bool doesChaplainBlock = true, bool hideActions = true, bool polymorphPossessor = true, bool doesImmuneBlock = true)
    {
        var swapEv = new BeforeMindSwappedEvent();
        RaiseLocalEvent(possessed, ref swapEv);

        var possessEv = new BeforeMindPossessEvent(doesImmuneBlock, doesMindshieldBlock, doesChaplainBlock);
        RaiseLocalEvent(possessed, ref possessEv); // Arcane-Edit: swapEv > possessEv

        if (swapEv.Cancelled)
        {
            _popup.PopupEntity(Loc.GetString($"possession-fail-target-{swapEv.Message}"), possessor, possessor);
            return false;
        }

        if (possessEv.Cancelled)
        {
            _popup.PopupEntity(Loc.GetString($"possession-fail-target-{possessEv.Message}"), possessor, possessor);
            return false;
        }

        if (!_mind.TryGetMind(possessor, out var possessorMind, out _))
            return false;

        DoPossess(possessed, possessor, possessionDuration, possessorMind, pacifyPossessed, hideActions, polymorphPossessor);
        return true;
    }

    private void DoPossess(EntityUid? possessedNullable, EntityUid possessor, TimeSpan possessionDuration, EntityUid possessorMind, bool pacifyPossessed, bool hideActions, bool polymorphPossessor)
    {
        if (possessedNullable is not { } possessed)
            return;

        var possessedComp = EnsureComp<PossessedComponent>(possessed);
        possessedComp.HideActions = hideActions;

        // Arcane-Edit-Start: The victim's ban may leave with their mind; it is not body-native pacification.
        if (pacifyPossessed)
            possessedComp.WasPacified = !_pacification.TryApplyPossessionPacification(possessed);
        // Arcane-Edit-End

        possessedComp.PolymorphEntity = polymorphPossessor;

        EntityUid currentFollowedEntity = possessor;

        if (polymorphPossessor)
        {
            var polymorphedEntity = _polymorph.PolymorphEntity(possessor, possessedComp.Polymorph);

            if (polymorphedEntity != null && !TerminatingOrDeleted(polymorphedEntity.Value))
            {
                possessedComp.PossessorPolymorph = polymorphedEntity.Value; // Arcane
                UpdateFollowersToNewEntity(possessor, polymorphedEntity.Value);
                currentFollowedEntity = polymorphedEntity.Value;
            }
        }

        // Get the possession time.
        possessedComp.PossessionEndTime = _timing.CurTime + possessionDuration;
        Dirty(possessed, possessedComp);

        // Store possessors original information.
        possessedComp.PossessorOriginalEntity = possessor;
        possessedComp.PossessorMindId = possessorMind;

        // Store possessed original info
        possessedComp.OriginalEntity = possessed;

        if (_mind.TryGetMind(possessed, out var possessedMind, out _))
        {
            possessedComp.OriginalMindId = possessedMind;

            // Nobodies gonna know.
            var dummy = Spawn("FoodSnackLollypop", MapCoordinates.Nullspace);
            _container.Insert(dummy, possessedComp.PossessedContainer);

            _mind.TransferTo(possessedMind, dummy);
        }

        // Transfer into target
        _mind.TransferTo(possessorMind, possessed);

        // After the mind transfer, ghosts should follow the possessed entity (where the mind now is)
        if (!TerminatingOrDeleted(currentFollowedEntity))
        {
            UpdateFollowersToNewEntity(currentFollowedEntity, possessed);
        }

        // SFX
        _popup.PopupEntity(Loc.GetString("possession-popup-self"), possessedMind, possessedMind, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("possession-popup-others", ("target", possessed)), possessed, PopupType.MediumCaution);
        _audio.PlayPvs(possessedComp.PossessionSound, possessed);

        Log.Info($"{ToPrettyString(possessor)} possessed {ToPrettyString(possessed)}");
        _admin.Add(LogType.Mind, LogImpact.High, $"{ToPrettyString(possessor)} possessed {ToPrettyString(possessed)}");
    }

    private void UpdateFollowersToNewEntity(EntityUid oldEntity, EntityUid newEntity)
    {
        if (!TryComp<FollowedComponent>(oldEntity, out var followed))
            return;

        var followers = new List<EntityUid>(followed.Following);

        foreach (var follower in followers)
        {
            if (HasComp<GhostComponent>(follower))
            {
                _follower.StartFollowingEntity(follower, newEntity);
            }
        }
    }

    // Can't possess polymorphed entities. Sends you straight to the shadow realm if you do.
    private void OnPossessPolymorph(Entity<PolymorphedEntityComponent> ent, ref BeforeMindPossessEvent args)
    {
        if (args.Cancelled)
            return;

        args.Message = "polymorphed";
        args.Cancelled = true;
    }
}
