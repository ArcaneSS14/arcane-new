using Content.Arcane.Common.CCVar;
using Content.Arcane.Shared.RoundIntro;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;

namespace Content.Arcane.Server.RoundIntro;

/// <summary>
///     Presents the assigned role after spawn hooks have run, without affecting admission to the round.
/// </summary>
public sealed partial class RoundIntroSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedJobSystem _jobs = default!;

    private const int MaxColleagues = 4;
    private readonly List<PlayerSpawnCompleteEvent> _pending = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _pending.Clear());
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (!ev.Silent && _cfg.GetCVar(ArcaneCVars.RoundIntro))
            _pending.Add(ev);
    }

    public override void Update(float frameTime)
    {
        if (_pending.Count == 0)
            return;

        if (_cfg.GetCVar(ArcaneCVars.RoundIntro))
            SendIntros();

        _pending.Clear();
    }

    private void SendIntros()
    {
        var departments = new Dictionary<ProtoId<JobPrototype>, List<DepartmentPrototype>>();
        // Store only enough public crew entries to show a full card, including if one entry is the viewer.
        var crew = new Dictionary<(EntityUid, string), List<(EntityUid, RoundIntroColleague)>>();
        foreach (var spawn in _pending)
        {
            if (spawn.LateJoin || spawn.Player.Status != SessionStatus.InGame ||
                spawn.Player.AttachedEntity != spawn.Mob || TerminatingOrDeleted(spawn.Mob) ||
                spawn.JobId is not { } job)
                continue;

            if (!departments.TryGetValue(job, out var choices))
            {
                _jobs.TryGetAllDepartments(job, out choices);
                departments.Add(job, choices);
            }

            foreach (var department in choices)
            {
                var key = (spawn.Station, department.ID);
                if (!crew.TryGetValue(key, out var members))
                    crew.Add(key, members = new());
                if (members.Count <= MaxColleagues)
                    members.Add((spawn.Mob, new RoundIntroColleague(Name(spawn.Mob), job)));
            }
        }

        foreach (var spawn in _pending)
        {
            if (spawn.Player.Status != SessionStatus.InGame ||
                spawn.Player.AttachedEntity is not { } entity || TerminatingOrDeleted(entity) ||
                !_minds.TryGetMind(spawn.Player, out var mindId, out var mind) || mind.OwnedEntity != entity)
                continue;

            var isCrewBody = entity == spawn.Mob;
            ProtoId<JobPrototype>? job = isCrewBody && spawn.JobId is { } jobId ? jobId : null;
            ProtoId<JobAlternateTitlePrototype>? alternateTitle = null;
            if (job is { } baseJob && _cfg.GetCVar(ArcaneCVars.AlternateJobTitlesEnabled)
                && spawn.Profile.JobAlternateTitles.TryGetValue(baseJob, out var title)
                && _prototypes.TryIndex(baseJob, out var jobPrototype)
                && jobPrototype.AlternateTitles.Contains(title)
                && _prototypes.HasIndex(title))
                alternateTitle = title;

            ProtoId<AntagPrototype>? antagonist = null;
            foreach (var role in _roles.MindGetAllRoleInfo(mindId))
            {
                if (!role.Antagonist || !_prototypes.HasIndex<AntagPrototype>(role.Prototype))
                    continue;

                antagonist = role.Prototype;
                break;
            }

            var colleagues = new List<RoundIntroColleague>(MaxColleagues);
            if (!spawn.LateJoin && job is { } crewJob && departments.TryGetValue(crewJob, out var choices))
            {
                DepartmentPrototype? best = null;
                foreach (var choice in choices)
                {
                    if (best == null || (choice.Primary && !best.Primary) ||
                        (choice.Primary == best.Primary && DepartmentUIComparer.Instance.Compare(choice, best) < 0))
                        best = choice;
                }

                if (best != null && crew.TryGetValue((spawn.Station, best.ID), out var members))
                {
                    foreach (var (member, info) in members)
                    {
                        if (member != entity && colleagues.Count < MaxColleagues)
                            colleagues.Add(info);
                    }
                }
            }

            var station = isCrewBody && !TerminatingOrDeleted(spawn.Station)
                ? Name(spawn.Station)
                : null;
            RaiseNetworkEvent(new RoundIntroEvent(GetNetEntity(entity), Name(entity), job, alternateTitle,
                alternateTitle != null ? spawn.Profile.Gender : null, antagonist, station, colleagues.ToArray()),
                spawn.Player.Channel);
        }
    }
}
