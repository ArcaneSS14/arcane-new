using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.Audio.Jukebox;

/// <summary>
/// A native, themed button with a small icon that follows its interaction state.
/// </summary>
public sealed class JukeboxDeckButton : Button
{
    private readonly TextureRect _icon = new()
    {
        SetSize = new(16, 16),
        VerticalAlignment = VAlignment.Center,
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
        Visible = false
    };

    public JukeboxDeckButton()
    {
        MinHeight = 32;
        Label.Orphan();
        var row = new BoxContainer
        {
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            SeparationOverride = 6
        };
        row.AddChild(_icon);
        row.AddChild(Label);
        AddChild(row);
    }

    /// <summary>
    /// Uses an existing game texture without changing the button's hit area or label.
    /// </summary>
    public void SetIcon(string path, bool showText = true)
    {
        _icon.Texture = IoCManager.Resolve<IResourceCache>().GetResource<TextureResource>(path).Texture;
        _icon.Visible = true;
        Label.Visible = showText;
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        if (_icon == null)
            return;

        _icon.Modulate = DrawMode == DrawModeEnum.Disabled
            ? Color.FromHex("#FFFFFF73")
            : Color.White;
    }
}
