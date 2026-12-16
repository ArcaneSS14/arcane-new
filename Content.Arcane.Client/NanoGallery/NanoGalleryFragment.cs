using System.Globalization;
using System.Linq;
using Content.Client.Localizations;
using Content.Arcane.Shared.NanoGallery;
using Content.Client._Arcane.PDA;
using Content.Shared.CartridgeLoader;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.NanoGallery;

internal sealed partial class NanoGalleryFragment : BoxContainer, IPdaThemeable, IPdaLayoutAware
{
    private readonly DynamicLocalizationManager _locale = IoCManager.Resolve<DynamicLocalizationManager>();
    private readonly Action<CartridgeMessageEvent> _send;
    private readonly LineEdit _title = new() { IsValid = text => text.Length <= 64 };
    private Guid? _editing;
    private readonly Label _capacity = new();
    private readonly BoxContainer _content = new() { Orientation = LayoutOrientation.Vertical, SeparationOverride = 6 };
    private readonly Dictionary<Guid, PdaMediaImage> _images = new();
    private readonly Dictionary<Guid, PdaMediaThumbnail> _thumbnails = new();
    private List<PdaMediaEntry> _entries = new();
    private PdaInteriorPalette? _palette;
    private PdaMediaEntry? _selected;
    private float _nextRequest;
    private int _columns = 2;
    private int _requestCursor;

    public NanoGalleryFragment(Action<CartridgeMessageEvent> send)
    {
        _send = send;
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        VerticalExpand = true;
        SeparationOverride = 6;
        AddChild(_capacity);
        var scroll = new ScrollContainer { HorizontalExpand = true, VerticalExpand = true, HScrollEnabled = false };
        scroll.AddChild(_content);
        AddChild(scroll);
        Rebuild();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _locale.CultureChanged += OnCultureChanged;
        Rebuild();
    }

    protected override void ExitedTree()
    {
        _locale.CultureChanged -= OnCultureChanged;
        _images.Clear();
        _editing = null;
        base.ExitedTree();
    }

    private void OnCultureChanged(CultureInfo previous, CultureInfo current) => Rebuild();

    public void ApplyState(NanoGalleryUiState state)
    {
        _entries = state.Entries;
        foreach (var id in _images.Keys.ToArray())
        {
            if (!_entries.Exists(entry => entry.ImageId == id))
                _images.Remove(id);
        }

        if (_selected is { } selected)
            _selected = _entries.Find(entry => entry.ImageId == selected.ImageId);

        Rebuild();
    }

    public void ApplyImage(PdaMediaImageMessage reply)
    {
        if (!_entries.Exists(entry => entry.ImageId == reply.ImageId) || !reply.Image.IsValid())
            return;

        _images[reply.ImageId] = reply.Image;
        if (_thumbnails.TryGetValue(reply.ImageId, out var thumbnail))
            thumbnail.SetImage(reply.Image);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _nextRequest -= args.DeltaSeconds;
        if (_nextRequest > 0 || !VisibleInTree)
            return;

        // Cycle through displayed entries even if one response was throttled or lost.
        for (var i = 0; i < _entries.Count; i++)
        {
            var id = _entries[_requestCursor % _entries.Count].ImageId;
            _requestCursor = (_requestCursor + 1) % _entries.Count;
            if (!_thumbnails.ContainsKey(id) || _images.ContainsKey(id))
                continue;

            _send(new PdaMediaImageRequest(id));
            _nextRequest = 0.18f;
            return;
        }
    }

    public void ApplyPdaTheme(in PdaInteriorPalette palette)
    {
        _palette = palette;
        PdaInteriorTheme.ApplyTo(_capacity, palette);
        PdaInteriorTheme.ApplyTo(_content, palette);
    }

    public void ApplyPdaLayout(bool landscape, float width)
    {
        var columns = width >= 540 ? 4 : width >= 380 ? 3 : 2;
        if (columns == _columns)
            return;

        _columns = columns;
        Rebuild();
    }

    private void Rebuild()
    {
        _capacity.Text = Loc.GetString("nano-gallery-capacity", ("count", _entries.Count));
        _content.RemoveAllChildren();
        _thumbnails.Clear();
        if (_selected is { } entry)
        {
            _content.AddChild(MakeButton("nano-gallery-back", () => { _selected = null; Rebuild(); }));
            _content.AddChild(MakeThumbnail(entry, 192));
            if (_editing != entry.ImageId)
            {
                _title.Text = entry.Title;
                _editing = entry.ImageId;
            }

            _content.AddChild(_title);
            var rename = MakeButton("nano-gallery-rename", () =>
            {
                if (string.IsNullOrWhiteSpace(_title.Text))
                    return;

                _editing = null;
                _send(new NanoGalleryEditMessage(entry.ImageId, _title.Text));
            });
            _content.AddChild(rename);
            _content.AddChild(MakeButton("nano-gallery-delete", () => _send(new NanoGalleryEditMessage(entry.ImageId, null))));
        }
        else
        {
            _editing = null;
            _content.AddChild(new Label { Text = Loc.GetString("nano-gallery-hint"), ClipText = true });
            var grid = new GridContainer { Columns = _columns };
            _content.AddChild(grid);
            foreach (var item in _entries)
            {
                var card = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
                card.AddChild(MakeThumbnail(item, 64));
                var source = Loc.GetString(item.SourceKind switch
                {
                    PdaMediaSourceKind.Photo => "nano-gallery-photo",
                    PdaMediaSourceKind.Board => "nano-gallery-board",
                    _ => "nano-gallery-canvas",
                });
                card.AddChild(new Label { Text = $"{source} · {item.SavedAt:hh\\:mm\\:ss}" });
                card.AddChild(new Label { Text = item.Title, ClipText = true, HorizontalExpand = true });
                var button = new ContainerButton { ToolTip = item.Title, HorizontalExpand = true };
                button.OnPressed += _ => { _selected = item; Rebuild(); };
                button.AddChild(card);
                grid.AddChild(button);
            }
        }

        if (_palette is { } palette)
            ApplyPdaTheme(palette);
    }

    private PdaMediaThumbnail MakeThumbnail(PdaMediaEntry entry, int height)
    {
        var thumbnail = new PdaMediaThumbnail { SetHeight = height, HorizontalExpand = true };
        if (_images.TryGetValue(entry.ImageId, out var image))
            thumbnail.SetImage(image);

        _thumbnails[entry.ImageId] = thumbnail;
        return thumbnail;
    }

    private static Button MakeButton(string key, Action action)
    {
        var button = new Button { Text = Loc.GetString(key) };
        button.OnPressed += _ => action();
        return button;
    }
}
