using System.Linq;
using Content.Arcane.Shared.ReadyManifest;
using Content.Shared.Roles;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Arcane.Client.ReadyManifest;

/// <summary>
/// Shows a searchable lobby roster and lets an administrator queue one job per player.
/// </summary>
[GenerateTypedNameReferences]
public sealed partial class RoundstartJobsWindow : DefaultWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IEntitySystemManager _systems = default!;

    private RosterPlayer[] _players = [];
    private ProtoId<JobPrototype>[] _jobs = [];
    private NetUserId? _player;
    private ProtoId<JobPrototype>? _job;

    public event Action<NetUserId, ProtoId<JobPrototype>?>? ChangeRequested;

    public RoundstartJobsWindow()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        PlayerFilter.OnTextChanged += _ =>
        {
            RefreshPlayers();
            RefreshSelection();
        };
        JobFilter.OnTextChanged += _ =>
        {
            RefreshJobs();
            RefreshSelection();
        };
        Assign.OnPressed += _ => Change(_job);
        Remove.OnPressed += _ => Change(null);
        RefreshSelection();
    }

    public void Update(RoundstartJobsState state)
    {
        _players = state.Players;
        if (_player is { } current && !_players.Any(item => item.User == current))
            _player = null;

        var jobsChanged = !_jobs.AsSpan().SequenceEqual(state.Jobs);
        _jobs = state.Jobs;
        if (_job is { } job && !_jobs.Contains(job))
            _job = null;

        Summary.Text = Loc.GetString("roundstart-jobs-summary", ("count", _players.Count(player => player.Job != null)));
        RefreshPlayers();
        if (jobsChanged)
            RefreshJobs();
        RefreshSelection();
    }

    private void RefreshPlayers()
    {
        Players.RemoveAllChildren();
        var query = PlayerFilter.Text.Trim();
        foreach (var item in _players
                     .Where(item => item.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                     .OrderByDescending(item => item.Job != null)
                     .ThenBy(item => item.Name))
        {
            var status = Loc.GetString(item.Status switch
            {
                RosterPlayerStatus.Ready => "roundstart-jobs-ready",
                RosterPlayerStatus.NotReady => "roundstart-jobs-not-ready",
                _ => "roundstart-jobs-offline",
            });
            var row = new Button
            {
                Text = Loc.GetString("roundstart-jobs-player-row",
                    ("name", item.Name), ("status", status), ("job", JobName(item.Job))),
                HorizontalExpand = true,
                TextAlign = Label.AlignMode.Left,
                ClipText = true,
                ToggleMode = true,
                Pressed = _player == item.User,
            };
            row.OnPressed += _ =>
            {
                _player = item.User;
                _job = item.Job;
                RefreshPlayers();
                RefreshJobs();
                RefreshSelection();
            };
            Players.AddChild(row);
        }
    }

    private void RefreshJobs()
    {
        Jobs.RemoveAllChildren();
        var query = JobFilter.Text.Trim();
        var sprites = _systems.GetEntitySystem<SpriteSystem>();
        foreach (var job in _jobs
                     .Select(id => _prototypes.TryIndex(id, out var prototype) ? prototype : null)
                     .OfType<JobPrototype>()
                     .Where(job => job.LocalizedName.Contains(query, StringComparison.OrdinalIgnoreCase)
                                   || job.ID.Contains(query, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(job => job.LocalizedName))
        {
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
            if (_prototypes.TryIndex(job.Icon, out var icon))
            {
                row.AddChild(new TextureRect
                {
                    Texture = sprites.Frame0(icon.Icon),
                    MinSize = new Vector2(18, 18),
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                    VerticalAlignment = VAlignment.Center,
                });
            }

            var button = new Button
            {
                Text = job.LocalizedName,
                ClipText = true,
                ToolTip = job.LocalizedDescription,
                TextAlign = Label.AlignMode.Left,
                ToggleMode = true,
                Pressed = _job?.Id == job.ID,
                HorizontalExpand = true,
            };
            button.OnPressed += _ =>
            {
                _job = job.ID;
                RefreshJobs();
                RefreshSelection();
            };
            row.AddChild(button);
            Jobs.AddChild(row);
        }
    }

    private void Change(ProtoId<JobPrototype>? job)
    {
        if (_player is { } player)
            ChangeRequested?.Invoke(player, job);
    }

    private void RefreshSelection()
    {
        if (_player is not { } player)
        {
            Selection.Text = Loc.GetString("roundstart-jobs-select-player");
            Remove.Disabled = true;
            Assign.Disabled = true;
            return;
        }

        var row = _players.First(item => item.User == player);
        var visiblePlayer = row.Name.Contains(PlayerFilter.Text.Trim(), StringComparison.OrdinalIgnoreCase);
        var visibleJob = _job is { } selected && (JobName(selected).Contains(JobFilter.Text.Trim(), StringComparison.OrdinalIgnoreCase)
            || selected.Id.Contains(JobFilter.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        Selection.Text = Loc.GetString("roundstart-jobs-selection", ("name", row.Name), ("job", JobName(_job)));
        Remove.Disabled = !visiblePlayer || row.Job is null;
        Assign.Disabled = !visiblePlayer || !visibleJob || row.Job == _job;
    }

    private string JobName(ProtoId<JobPrototype>? job) =>
        job is { } id && _prototypes.TryIndex(id, out var definition)
            ? definition.LocalizedName
            : Loc.GetString("roundstart-jobs-none");
}
