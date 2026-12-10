using Content.Client.CharacterInfo;
using Content.Client.Ghost;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.Emotes;

public sealed partial class RpBinderController
{
    private static readonly TimeSpan DepartmentRefresh = TimeSpan.FromMilliseconds(350);
    private CharacterInfoSystem? _characterInfo;
    private EntityUid? _roleOwner;
    private ProtoId<JobPrototype>? _reportedJob;
    private ProtoId<JobPrototype>? _lastJob;
    private bool _requestedRole;
    private TimeSpan _nextDepartmentRefresh;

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
        _roleOwner = null;
        _reportedJob = null;
        _lastJob = null;
        _requestedRole = false;
        CurrentDepartment = null;
        DepartmentIcon = null;
    }

    private void OnCharacterRole(CharacterInfoSystem.CharacterData data)
    {
        if (data.Entity != _player.LocalEntity || data.Entity != _roleOwner)
            return;

        _reportedJob = data.JobId;
        UpdateDepartment(force: true);
    }

    /// <summary>Reads the local character's job, preferring its primary department over secondary ones.</summary>
    private void UpdateDepartment(bool force = false)
    {
        var now = _timing.RealTime;
        var player = _player.LocalEntity;
        if (!force && player == _roleOwner && now < _nextDepartmentRefresh)
            return;

        if (player != _roleOwner)
        {
            _roleOwner = player;
            _reportedJob = null;
            _requestedRole = false;
        }

        _nextDepartmentRefresh = now + DepartmentRefresh;
        var jobs = _entities.System<SharedJobSystem>();
        ProtoId<JobPrototype>? job = null;
        if (player is { } entity && !_entities.System<GhostSystem>().IsGhost)
        {
            if (_entities.System<SharedMindSystem>().TryGetMind(entity, out var mind, out _) &&
                jobs.MindTryGetJobId(mind, out var replicated))
            {
                job = replicated;
            }
            else
            {
                job = _reportedJob;
                if (!_requestedRole)
                {
                    // Same self-only query as the character panel, at most once per body if needed.
                    _requestedRole = true;
                    _characterInfo?.RequestCharacterInfo();
                }
            }
        }

        if (job == _lastJob)
            return;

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
}
