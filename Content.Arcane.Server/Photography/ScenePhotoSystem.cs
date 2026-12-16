using Content.Arcane.Shared.Photography;
using Content.Shared.ActionBlocker;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Photography;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Photography;

public sealed partial class ScenePhotoSystem : EntitySystem
{
    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan CaptureInterval = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(10);

    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ScenePhotoAuditSystem _audit = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private ScenePhotoVisibilitySystem _visibility = default!;

    private readonly Dictionary<NetUserId, Capture> _pending = new();
    private readonly Dictionary<NetUserId, TimeSpan> _nextCapture = new();
    private readonly HashSet<EntityUid> _stored = new();
    private readonly HashSet<(EntityUid Photo, EntityUid Viewer)> _sentImages = new();
    private readonly List<NetUserId> _expired = new();
    private TimeSpan _nextSweep;
    private uint _ticket;
    private int _roundShots;

    private readonly record struct Capture(uint Ticket, EntityUid Actor, EntityUid Camera, EntityUid Photo, MapCoordinates Center, TimeSpan Until);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PictureTakerComponent, PhotographPrintedEvent>(OnPrinted);
        SubscribeLocalEvent<ScenePhotoComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ScenePhotoComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ScenePhotoComponent, GetVerbsEvent<AlternativeVerb>>(OnVerbs);
        SubscribeLocalEvent<ScenePhotoComponent, UseInHandEvent>(OnUsePhoto, before: [typeof(ActivatableUISystem)]);
        SubscribeLocalEvent<ScenePhotoComponent, BoundUIClosedEvent>(OnClose);
        Subs.BuiEvents<ScenePhotoComponent>(ScenePhotoUiKey.Key, s => s.Event<ScenePhotoLoadMessage>(OnLoad));
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        _net.RegisterNetMessage<ScenePhotoUploadMessage>(OnCapture, NetMessageAccept.Server);
    }

    private void OnStartPhoto(EntityUid uid)
    {
        _stored.Add(uid);
        if (!_ui.HasUi(uid, ScenePhotoUiKey.Key))
            _ui.SetUi(uid, ScenePhotoUiKey.Key, new InterfaceData("ScenePhotoBoundUserInterface"));
    }

    private void OnStartup(Entity<ScenePhotoComponent> ent, ref ComponentStartup args)
    {
        if (ScenePhotoRules.ValidImage(ent.Comp.Pixels))
            OnStartPhoto(ent.Owner);
    }

    private void OnShutdown(Entity<ScenePhotoComponent> ent, ref ComponentShutdown args)
    {
        _stored.Remove(ent.Owner);
        _sentImages.RemoveWhere(entry => entry.Photo == ent.Owner);
    }

    // The shutter is already paid for; selecting the other hand does not revoke the capture.
    private bool CanFinishCapture(EntityUid actor, EntityUid camera)
        => !TerminatingOrDeleted(actor) && !TerminatingOrDeleted(camera) &&
           _hands.IsHolding(actor, camera) && _blocker.CanInteract(actor, camera) &&
           TryComp<EyeComponent>(actor, out var eye) && eye.Target == null && eye.DrawFov;

    private void OnPrinted(Entity<PictureTakerComponent> ent, ref PhotographPrintedEvent ev)
    {
        if (!_players.TryGetSessionByEntity(ev.Photographer, out var session))
            return;

        if (!ev.CaptureAllowed)
        {
            ShowPaperFallback(session);
            return;
        }

        var now = _timing.RealTime;
        ExpireCaptures(now);
        if (_pending.Count >= ScenePhotoRules.PendingLimit ||
            _roundShots + _pending.Count >= ScenePhotoRules.RoundLimit ||
            _stored.Count + _pending.Count >= ScenePhotoRules.LiveLimit ||
            _hands.GetActiveItem(ev.Photographer) != ent.Owner || !CanFinishCapture(ev.Photographer, ent.Owner) ||
            _nextCapture.GetValueOrDefault(session.UserId) > now)
        {
            ShowPaperFallback(session);
            return;
        }

        var actor = Transform(ev.Photographer);
        MapCoordinates center;
        if (ev.Subject is { } subject && !TerminatingOrDeleted(subject))
        {
            if (!_interaction.InRangeUnobstructed(ev.Photographer, subject, ScenePhotoRules.SubjectRange))
            {
                ShowPaperFallback(session);
                return;
            }
            center = _transform.GetMapCoordinates(subject);
        }
        else
        {
            var origin = _transform.GetMapCoordinates(ev.Photographer);
            var position = origin.Position + _transform.GetWorldRotation(actor).ToWorldVec();
            var aim = new MapCoordinates(position, origin.MapId);
            center = _interaction.InRangeUnobstructed(origin, aim, ScenePhotoRules.SubjectRange) ? aim : origin;
        }

        if (actor.MapUid is not { } map || actor.MapID != center.MapId || !_visibility.CanPhotographScene(center))
        {
            ShowPaperFallback(session);
            return;
        }

        var ticket = ++_ticket;
        _pending[session.UserId] = new Capture(ticket, ev.Photographer, ent.Owner, ev.Photograph, center, now + CaptureTimeout);
        _nextCapture[session.UserId] = now + CaptureInterval;
        var coordinates = _transform.ToCoordinates(map, center);
        RaiseNetworkEvent(new SceneCaptureRequest(ticket, GetNetCoordinates(coordinates)), session.Channel);
    }

    private void OnCapture(ScenePhotoUploadMessage reply)
    {
        if (!reply.HasPayload || !_players.TryGetSessionByChannel(reply.MsgChannel, out var session))
            return;

        CompleteCapture(session, reply.Ticket, reply.TakePixels);
    }

    internal void CompleteCapture(ICommonSession session, uint ticket, Func<byte[]?> takePixels)
    {
        if (!_pending.TryGetValue(session.UserId, out var shot) || ticket != shot.Ticket)
            return;

        _pending.Remove(session.UserId);
        if (session.AttachedEntity != shot.Actor)
            return;

        if (shot.Until <= _timing.RealTime ||
            !CanFinishCapture(shot.Actor, shot.Camera) || TerminatingOrDeleted(shot.Photo) ||
            !_visibility.CanPhotographScene(shot.Center) ||
            _stored.Count >= ScenePhotoRules.LiveLimit || _roundShots >= ScenePhotoRules.RoundLimit ||
            takePixels() is not { Length: ScenePhotoRules.PixelBytes } pixels)
        {
            ShowPaperFallback(session);
            return;
        }

        var photo = EnsureComp<ScenePhotoComponent>(shot.Photo);
        photo.Pixels = pixels;
        _roundShots++;
        OnStartPhoto(shot.Photo);
        _audit.LogCapture((shot.Photo, photo), shot.Actor, shot.Camera);
    }

    private bool CanView(EntityUid viewer, EntityUid photo)
        => _blocker.CanInteract(viewer, photo) && _interaction.IsAccessible(viewer, photo) &&
           _interaction.InRangeUnobstructed(viewer, photo);

    private void OnUsePhoto(EntityUid uid, ScenePhotoComponent photo, UseInHandEvent ev)
    {
        if (!ev.Handled && ScenePhotoRules.ValidImage(photo.Pixels) && _hands.GetActiveItem(ev.User) == uid &&
            CanView(ev.User, uid))
            ev.Handled = _ui.TryOpenUi(uid, ScenePhotoUiKey.Key, ev.User);
    }

    private void OnVerbs(Entity<ScenePhotoComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !ScenePhotoRules.ValidImage(ent.Comp.Pixels))
            return;

        var viewer = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("scene-photo-view"),
            Priority = 5,
            Act = () =>
            {
                if (!TerminatingOrDeleted(ent.Owner) && CanView(viewer, ent.Owner))
                    _ui.TryOpenUi(ent.Owner, ScenePhotoUiKey.Key, viewer);
            },
        });
    }

    private void OnLoad(Entity<ScenePhotoComponent> ent, ref ScenePhotoLoadMessage args)
    {
        if (!_ui.IsUiOpen(ent.Owner, ScenePhotoUiKey.Key, args.Actor) ||
            ent.Comp.Pixels is not { Length: ScenePhotoRules.PixelBytes } pixels ||
            !CanView(args.Actor, ent.Owner) || !_sentImages.Add((ent.Owner, args.Actor)))
            return;

        _ui.ServerSendUiMessage(ent.Owner, ScenePhotoUiKey.Key, new ScenePhotoImageMessage(pixels), args.Actor);
    }

    private void OnClose(Entity<ScenePhotoComponent> ent, ref BoundUIClosedEvent args)
    {
        if (Equals(args.UiKey, ScenePhotoUiKey.Key))
            _sentImages.Remove((ent.Owner, args.Actor));
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _pending.Clear();
        _nextCapture.Clear();
        _sentImages.Clear();
        _roundShots = 0;
    }

    private void ShowPaperFallback(ICommonSession session)
        => _popup.PopupCursor(Loc.GetString("scene-photo-paper-fallback"), session, PopupType.SmallCaution);

    private void ExpireCaptures(TimeSpan now)
    {
        foreach (var (user, shot) in _pending)
        {
            if (shot.Until <= now)
                _expired.Add(user);
        }

        foreach (var user in _expired)
        {
            var shot = _pending[user];
            _pending.Remove(user);
            if (_players.TryGetSessionByEntity(shot.Actor, out var session) && session.UserId == user)
                ShowPaperFallback(session);
        }

        _expired.Clear();
    }

    public override void Update(float frameTime)
    {
        var now = _timing.RealTime;
        if (now < _nextSweep)
            return;

        _nextSweep = now + SweepInterval;
        ExpireCaptures(now);
        foreach (var (user, time) in _nextCapture)
        {
            if (time <= now)
                _expired.Add(user);
        }
        foreach (var user in _expired)
            _nextCapture.Remove(user);

        _expired.Clear();
    }
}
