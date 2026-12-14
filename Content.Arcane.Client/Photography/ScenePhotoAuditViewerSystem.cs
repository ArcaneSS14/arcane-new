using System.Linq;
using Content.Arcane.Shared.Photography;
using Content.Client.Administration.UI.CustomControls;
using Content.Client.Administration.UI.Logs;
using Content.Shared.Database;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Arcane.Client.Photography;

public sealed partial class ScenePhotoAuditViewerSystem : EntitySystem
{
    private const int WindowLimit = 4;
    private readonly Dictionary<Guid, AuditWindow> _windows = new();

    public override void Initialize()
    {
        SubscribeNetworkEvent<ScenePhotoAuditResponse>(OnImage);
        AdminLogsControl.LogControlsAdded += AddControl;
    }

    public override void Shutdown()
    {
        AdminLogsControl.LogControlsAdded -= AddControl;
        foreach (var entry in _windows.Values.ToArray())
            entry.Window.Close();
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

            RaiseNetworkEvent(new ScenePhotoAuditRequest(capturedRound, id));
        };
        label.OnVisibilityChanged += control => button.Visible = control.Visible;
        parent.AddChild(button);
    }

    private void OnImage(ScenePhotoAuditResponse ev)
    {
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
            body.AddChild(new Label { Text = Loc.GetString("scene-photo-log-missing") });

        _windows.Add(ev.Id, entry);
        window.OnClose += () =>
        {
            _windows.Remove(ev.Id);
            window.Dispose();
            entry.Texture?.Dispose();
        };
        window.OpenCentered();
    }

    private static void ShowImage(AuditWindow entry, byte[] pixels)
    {
        var texture = ScenePhotoTexture.Create(pixels);
        entry.Texture = texture;
        entry.Body.RemoveAllChildren();
        entry.Body.AddChild(new TextureRect
        {
            Texture = texture,
            MinSize = new Vector2(288, 288),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            HorizontalExpand = true,
            VerticalExpand = true,
        });
        entry.Body.AddChild(ScenePhotoTexture.Disclaimer());
    }

    private sealed class AuditWindow(DefaultWindow window, BoxContainer body)
    {
        public readonly DefaultWindow Window = window;
        public readonly BoxContainer Body = body;
        public OwnedTexture? Texture;
    }
}
