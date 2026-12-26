using System.Globalization;
using System.Linq;
using Content.Arcane.Shared.ReadyManifest;
using Content.Client.Localizations;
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
    [Dependency] private DynamicLocalizationManager _localization = default!;

    private RosterLockReason _lockReason;
    private RosterPlayer[] _players = [];
    private ProtoId<JobPrototype>[] _jobs = [];
    private NetUserId? _player;
    private ProtoId<JobPrototype>? _job;
    private bool _locked;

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

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += OnCultureChanged;
        RefreshLocalizedContent();
    }

    protected override void ExitedTree()
    {
        _localization.CultureChanged -= OnCultureChanged;
        base.ExitedTree();
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after) => RefreshLocalizedContent();

    private void RefreshLocalizedContent()
    {
        Title = RosterHeading.Text = Loc.GetString("roundstart-jobs-title");
        PlayersHeading.Text = Loc.GetString("roundstart-jobs-players");
        JobsHeading.Text = Loc.GetString("roundstart-jobs-jobs");
        PlayerFilter.PlaceHolder = Loc.GetString("roundstart-jobs-player-search");
        JobFilter.PlaceHolder = Loc.GetString("roundstart-jobs-job-search");
        Remove.Text = Loc.GetString("roundstart-jobs-remove");
        Assign.Text = Loc.GetString("roundstart-jobs-assign");
        RefreshLockMessage();
        RefreshSummary();
        RefreshPlayers();
        RefreshJobs();
        RefreshSelection();
    }

    public void Update(RoundstartJobsState state)
    {
        var wasLocked = _locked;
        _lockReason = state.LockReason;
        _locked = _lockReason != RosterLockReason.None;
        LockOverlay.Visible = _locked;
        RefreshLockMessage();
        Roster.Modulate = _locked ? Color.White.WithAlpha(0.24f) : Color.White;
        PlayerFilter.Editable = JobFilter.Editable = !_locked;
        if (_locked)
        {
            RefreshPlayers();
            RefreshJobs();
            RefreshSelection();
            return;
        }

        _players = state.Players;
        if (_player is { } current && !_players.Any(item => item.User == current))
            _player = null;

        var jobsChanged = !_jobs.AsSpan().SequenceEqual(state.Jobs);
        _jobs = state.Jobs;
        if (_job is { } job && !_jobs.Contains(job))
            _job = null;

        RefreshSummary();
        RefreshPlayers();
        if (jobsChanged || wasLocked)
            RefreshJobs();
        RefreshSelection();
    }

    private void RefreshLockMessage() =>
        LockMessage.Text = Loc.GetString(_lockReason == RosterLockReason.LobbyDisabled
            ? "roundstart-jobs-lock-no-lobby"
            : "roundstart-jobs-lock-round");

    private void RefreshSummary() =>
        Summary.Text = Loc.GetString("roundstart-jobs-summary",
            ("count", _players.Count(player => player.Job != null && !player.Pending)),
            ("pending", _players.Count(player => player.Pending)));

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
                    ("name", item.Name), ("status", status), ("job", item.Pending
                        ? Loc.GetString("roundstart-jobs-pending-job", ("job", JobName(item.Job)))
                        : JobName(item.Job))),
                HorizontalExpand = true,
                TextAlign = Label.AlignMode.Left,
                ClipText = true,
                ToggleMode = true,
                Disabled = _locked,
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
                Disabled = _locked,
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
        if (!_locked && _player is { } player)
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
        Remove.Disabled = _locked || !visiblePlayer || row.Job is null;
        Assign.Disabled = _locked || !visiblePlayer || !visibleJob || row.Status == RosterPlayerStatus.Offline
            || row.Job == _job && (row.Pending ? row.Status != RosterPlayerStatus.Ready : row.Status == RosterPlayerStatus.Ready);
    }

    private string JobName(ProtoId<JobPrototype>? job) =>
        job is { } id && _prototypes.TryIndex(id, out var definition)
            ? definition.LocalizedName
            : Loc.GetString("roundstart-jobs-none");
}
