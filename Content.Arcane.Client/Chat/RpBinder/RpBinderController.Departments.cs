using Content.Client.CharacterInfo;
using Content.Client.Ghost;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Arcane.Client.Chat.RpBinder;

public sealed partial class RpBinderController
{
    private static readonly TimeSpan DepartmentRefresh = TimeSpan.FromMilliseconds(350);
    private CharacterInfoSystem? _characterInfo;
    private RoleFallback _roleFallback;
    private ProtoId<JobPrototype>? _lastJob;
    private TimeSpan _nextDepartmentRefresh;
    private bool _departmentPrototypesDirty;

    internal DepartmentPrototype? CurrentDepartment { get; private set; }
    internal SpriteSpecifier? DepartmentIcon { get; private set; }

    internal string DepartmentName(string? id)
        => id == null
            ? Loc.GetString("arcane-rp-general")
            : _prototypes.TryIndex<DepartmentPrototype>(id, out var dept)
                ? Loc.GetString(dept.Name)
                : Loc.GetString("arcane-rp-unknown-department");

    private void StartDepartmentTracking()
    {
        _characterInfo = _entities.System<CharacterInfoSystem>();
        _characterInfo.OnCharacterUpdate += OnCharacterRole;
        _nextDepartmentRefresh = default;
    }

    private void StopDepartmentTracking()
    {
        if (_characterInfo != null)
            _characterInfo.OnCharacterUpdate -= OnCharacterRole;
        _characterInfo = null;
        _roleFallback = default;
        _lastJob = null;
        CurrentDepartment = null;
        DepartmentIcon = null;
    }

    private void OnCharacterRole(CharacterInfoSystem.CharacterData data)
    {
        if (_roleFallback.Accept(data.Entity, _player.LocalEntity, data.JobId, _timing.RealTime))
            UpdateDepartment(force: true);
    }

    /// <summary>
    /// Updates the active department from the replicated job. Forced reads bypass polling for playback.
    /// </summary>
    private void UpdateDepartment(bool force = false)
    {
        var now = _timing.RealTime;
        var player = _player.LocalEntity;
        if (!force && player == _roleFallback.Owner && now < _nextDepartmentRefresh)
            return;

        _roleFallback.Follow(player);
        _nextDepartmentRefresh = now + DepartmentRefresh;
        var jobs = _entities.System<SharedJobSystem>();
        ProtoId<JobPrototype>? job = null;
        if (player is { } entity && !_entities.System<GhostSystem>().IsGhost)
        {
            if (_entities.System<SharedMindSystem>().TryGetMind(entity, out var mind, out _) &&
                jobs.MindTryGetJobId(mind, out var replicated))
            {
                job = replicated;
                _roleFallback.ObserveReplicated();
            }
            else
            {
                job = _roleFallback.ReportedJob;
                // The native endpoint builds the full character view, so query only as a rare fallback.
                if (_characterInfo is { } info && _roleFallback.TryScheduleRequest(now))
                    info.RequestCharacterInfo();
            }
        }

        if (job == _lastJob && !_departmentPrototypesDirty)
            return;

        _departmentPrototypesDirty = false;
        _lastJob = job;
        DepartmentPrototype? department = null;
        SpriteSpecifier? icon = null;
        if (job is { } id && _prototypes.TryIndex(id, out var jobPrototype))
        {
            if (!jobs.TryGetPrimaryDepartment(id.Id, out department))
                jobs.TryGetDepartment(id.Id, out department);
            if (_prototypes.TryIndex(jobPrototype.Icon, out JobIconPrototype? jobIcon))
                icon = jobIcon.Icon;
        }

        var changed = department?.ID != CurrentDepartment?.ID;
        CurrentDepartment = department;
        DepartmentIcon = icon;
        if (changed)
        {
            Cancel(false);
            _bindsDirty = true;
        }

        _window?.RefreshDepartments();
    }

    /// <summary>
    /// Uses character info only until the current body has a replicated job, with a bounded request cadence.
    /// </summary>
    internal struct RoleFallback
    {
        private static readonly TimeSpan RequestFloor = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan UnknownRoleRetry = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan KnownRoleRefresh = TimeSpan.FromSeconds(15);

        internal EntityUid? Owner { get; private set; }
        internal ProtoId<JobPrototype>? ReportedJob { get; private set; }
        private TimeSpan _nextAnyRequest;
        private TimeSpan _nextOwnerRequest;
        private bool _hadReplicatedRole;

        internal void Follow(EntityUid? owner)
        {
            if (Owner == owner)
                return;

            Owner = owner;
            ReportedJob = null;
            _nextOwnerRequest = default;
            _hadReplicatedRole = false;
        }

        internal bool Accept(EntityUid sender, EntityUid? local, ProtoId<JobPrototype>? job, TimeSpan now)
        {
            if (sender != local)
                return false;

            // Other native UI can receive the first response before this controller has observed the new body.
            Follow(local);
            if (_hadReplicatedRole)
                return false;

            ReportedJob = job;
            _nextOwnerRequest = now + (job == null ? UnknownRoleRetry : KnownRoleRefresh);
            return true;
        }

        internal void ObserveReplicated()
        {
            // Once replication established a role for this body, losing it means no current role.
            // A delayed character-info reply must not restore the old department.
            _hadReplicatedRole = true;
            ReportedJob = null;
        }

        internal bool TryScheduleRequest(TimeSpan now)
        {
            if (Owner == null || _hadReplicatedRole || now < _nextAnyRequest || now < _nextOwnerRequest)
                return false;

            _nextAnyRequest = now + RequestFloor;
            _nextOwnerRequest = now + (ReportedJob == null ? UnknownRoleRetry : KnownRoleRefresh);
            return true;
        }
    }
}
