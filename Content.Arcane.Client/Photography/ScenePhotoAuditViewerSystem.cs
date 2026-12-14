using System.Globalization;
using System.Linq;
using Content.Arcane.Shared.Photography;
using Content.Client.Administration.UI.CustomControls;
using Content.Client.Administration.UI.Logs;
using Content.Client.Localizations;
using Content.Shared.Database;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Photography;

public sealed partial class ScenePhotoAuditViewerSystem : EntitySystem
{
    private const int WindowLimit = 4;
    private const int PendingLimit = 16;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    [Dependency] private DynamicLocalizationManager _localization = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<Guid, AuditWindow> _windows = new();
    private readonly Dictionary<Guid, TimeSpan> _pending = new();

    public override void Initialize()
    {
        base.Initialize();
        _localization.CultureChanged += OnCultureChanged;
        SubscribeNetworkEvent<ScenePhotoAuditResponse>(OnImage);
        AdminLogsControl.LogControlsAdded += AddControl;
    }

    public override void Shutdown()
    {
        AdminLogsControl.LogControlsAdded -= AddControl;
        _localization.CultureChanged -= OnCultureChanged;
        _pending.Clear();
        foreach (var entry in _windows.Values.ToArray())
            entry.Window.Close();
        base.Shutdown();
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after)
    {
        foreach (var entry in _windows.Values)
        {
            entry.Window.Title = Loc.GetString("scene-photo-log-title");
            if (entry.Error is { } error)
                error.Text = Loc.GetString("scene-photo-log-missing");
            if (entry.Disclaimer is { } disclaimer)
                ScenePhotoTexture.SetDisclaimer(disclaimer);
        }
    }

    private void AddControl(AdminLogLabel label, Control parent, int round)
    {
        if (label.Log.Type != LogType.Action ||
            !ScenePhotoAuditReference.TryFind(label.Log.Message, out var capturedRound, out var id))
            return;

        var button = new Button
        {
            Text = Loc.GetString("scene-photo-log-view"),
            HorizontalAlignment = Control.HAlignment.Left,
            Visible = label.Visible,
        };
        button.OnPressed += _ =>
        {
            if (_windows.TryGetValue(id, out var existing))
            {
                existing.Window.MoveToFront();
                if (existing.Texture != null)
                    return;
            }

            RequestImage(capturedRound, id);
        };
        label.OnVisibilityChanged += control => button.Visible = control.Visible;
        parent.AddChild(button);
    }

    private void RequestImage(int round, Guid id)
    {
        var now = _timing.RealTime;
        // The server can throttle a request without answering. Expire claims before retrying,
        // and cap them so browsing the admin log cannot grow unbounded client state.
        foreach (var (pendingId, deadline) in _pending)
        {
            if (deadline <= now)
                _pending.Remove(pendingId);
        }

        if (_pending.Count >= PendingLimit || !_pending.TryAdd(id, now + RequestTimeout))
            return;

        RaiseNetworkEvent(new ScenePhotoAuditRequest(round, id));
    }

    private void OnImage(ScenePhotoAuditResponse ev)
    {
        // A late response must not bring back a window the admin chose to close.
        if (!_pending.Remove(ev.Id, out var deadline) || deadline <= _timing.RealTime)
            return;

        var pixels = ev.Pixels is { Length: ScenePhotoRules.PixelBytes } image ? image : null;
        if (_windows.TryGetValue(ev.Id, out var existing))
        {
            if (existing.Texture == null && pixels != null)
                ShowImage(existing, pixels);
            existing.Window.MoveToFront();
            return;
        }

        if (_windows.Count >= WindowLimit)
            _windows.First().Value.Window.Close();

        var window = new DefaultWindow
        {
            Title = Loc.GetString("scene-photo-log-title"),
            MinSize = new Vector2(322, 310),
        };
        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8),
        };
        window.Contents.AddChild(body);
        var entry = new AuditWindow(window, body);
        if (pixels != null)
            ShowImage(entry, pixels);
        else
        {
            var error = new Label { Text = Loc.GetString("scene-photo-log-missing") };
            entry.Error = error;
            body.AddChild(error);
        }

        _windows.Add(ev.Id, entry);
        window.OnClose += () =>
        {
            _windows.Remove(ev.Id);
            _pending.Remove(ev.Id);
            window.Dispose();
            entry.Texture?.Dispose();
        };
        window.OpenCentered();
    }

    private static void ShowImage(AuditWindow entry, byte[] pixels)
    {
        var texture = ScenePhotoTexture.Create(pixels);
        entry.Texture = texture;
        entry.Error = null;
        entry.Body.RemoveAllChildren();
        entry.Body.AddChild(new TextureRect
        {
            Texture = texture,
            MinSize = new Vector2(288, 288),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            HorizontalExpand = true,
            VerticalExpand = true,
        });
        var disclaimer = ScenePhotoTexture.Disclaimer();
        entry.Disclaimer = disclaimer;
        entry.Body.AddChild(disclaimer);
    }

    private sealed class AuditWindow(DefaultWindow window, BoxContainer body)
    {
        public readonly DefaultWindow Window = window;
        public readonly BoxContainer Body = body;
        public OwnedTexture? Texture;
        public Label? Error;
        public RichTextLabel? Disclaimer;
    }
}
