using Content.Arcane.Common.CCVar;
using Content.Arcane.Shared.Cleaning;
using Content.Server.Chat.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Tag;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Cleaning;

public sealed partial class AutoCleaningSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private TagSystem _tags = default!;

    private bool _enabled;
    private bool _inRound;
    private bool _warned;
    private TimeSpan? _next;
    private string _preset = string.Empty;
    private FloorCleaningPrototype? _settings;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, ArcaneCVars.AutoCleaningEnabled, value => { _enabled = value; ResetSchedule(); }, true);
        Subs.CVar(_cfg, ArcaneCVars.AutoCleaningPreset, value =>
        {
            _preset = value;
            _settings = null;
            ResetSchedule();
        }, true);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        _inRound = args.New == GameRunLevel.InRound;
        ResetSchedule();
    }

    private void ResetSchedule()
    {
        _next = null;
        _warned = false;
    }

    public override void Update(float frameTime)
    {
        if (!_enabled || !_inRound)
            return;

        if (_settings == null)
        {
            if (!_prototypes.TryIndex<FloorCleaningPrototype>(_preset, out var settings) ||
                settings.Interval <= TimeSpan.Zero || settings.Warning < TimeSpan.Zero)
                return;
            _settings = settings;
        }
        var now = _timing.CurTime;
        _next ??= now + _settings.Interval;
        if (now < _next)
            return;

        if (!_warned)
        {
            _warned = true;
            _next = now + _settings.Warning;
            _chat.DispatchGlobalAnnouncement(Loc.GetString("cent-com-cleaning-warning",
                ("seconds", _settings.Warning.TotalSeconds)), playSound: false, colorOverride: Color.Aqua);
            return;
        }

        var count = 0;
        var query = EntityQueryEnumerator<TagComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var tags, out var transform))
        {
            if (TerminatingOrDeleted(uid) || transform.Anchored ||
                (transform.ParentUid != transform.GridUid && transform.ParentUid != transform.MapUid) ||
                !_tags.HasAnyTag(tags, _settings.Tags) || _tags.HasAnyTag(tags, _settings.ExcludedTags))
                continue;
            QueueDel(uid);
            count++;
        }
        if (count > 0)
            _chat.DispatchGlobalAnnouncement(Loc.GetString("cent-com-cleaning-announce", ("count", count)),
                playSound: false, colorOverride: Color.Aqua);
        _next = now + _settings.Interval;
        _warned = false;
    }
}
