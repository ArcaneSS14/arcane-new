using System.Globalization;
using System.Linq;
using Content.Client.Localizations;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Arcane.Client.Chat.UI;

/// <summary>
/// Lets administrators choose a bundled object icon, texture, or RSI state.
/// </summary>
internal sealed class AnnouncementSpritePicker : DefaultWindow
{
    private const int ResultLimit = 64;
    private static readonly ResPath TextureRoot = new("/Textures");

    private readonly SpriteSystem _sprites = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<SpriteSystem>();
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly IResourceCache _resources = IoCManager.Resolve<IResourceCache>();
    private readonly DynamicLocalizationManager _locale = IoCManager.Resolve<DynamicLocalizationManager>();
    private readonly LineEdit _search = new() { HorizontalExpand = true };
    private readonly OptionButton _category = new();
    private readonly ItemList _results = new() { VerticalExpand = true };
    private readonly Label _status = new();
    private readonly Label _selection = new() { ClipText = true, HorizontalExpand = true };
    private readonly TextureRect _preview = new()
    {
        MinSize = new(42, 42),
        CanShrink = true,
        Stretch = TextureRect.StretchMode.KeepAspectCentered,
    };

    private readonly Button _remove = new();
    private readonly Button _confirm = new() { Disabled = true };
    private List<Entry>? _assets;
    private SpriteSpecifier? _picked;
    private bool _needsCultureSync;

    public event Action<SpriteSpecifier?>? OnPicked;

    public AnnouncementSpritePicker()
    {
        SetSize = new(570, 430);
        MinSize = new(420, 310);

        var body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6 };
        Contents.AddChild(body);

        var filters = new BoxContainer { SeparationOverride = 6 };
        body.AddChild(filters);
        filters.AddChild(_search);
        filters.AddChild(_category);
        _category.AddItem(string.Empty, 0);
        _category.AddItem(string.Empty, 1);
        _category.SelectId(0);

        body.AddChild(_results);
        body.AddChild(_status);

        var footer = new BoxContainer { SeparationOverride = 6 };
        footer.AddChild(_preview);
        footer.AddChild(_selection);
        footer.AddChild(_remove);
        footer.AddChild(_confirm);
        body.AddChild(footer);

        ApplyLocalization();

        _remove.OnPressed += _ => Finish(null);
        _confirm.OnPressed += _ =>
        {
            if (_picked is { } icon)
                Finish(icon);
        };
        _search.OnTextChanged += _ => Refresh();
        _category.OnItemSelected += args =>
        {
            _category.SelectId(args.Id);
            Refresh();
        };
        _results.OnItemSelected += args =>
        {
            if (_results[args.ItemIndex].Metadata is Entry entry)
                Select(entry);
        };
        _results.OnItemDeselected += _ => Select(null);
        Refresh();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _locale.CultureChanged += OnCultureChanged;
        ApplyLocalization();
        if (_needsCultureSync)
        {
            _needsCultureSync = false;
            Refresh(preserveSelection: true);
        }
    }

    protected override void ExitedTree()
    {
        _locale.CultureChanged -= OnCultureChanged;
        _needsCultureSync = true;
        base.ExitedTree();
    }

    private void OnCultureChanged(CultureInfo previous, CultureInfo current)
    {
        ApplyLocalization();
        Refresh(preserveSelection: true);
    }

    private void ApplyLocalization()
    {
        Title = Text("title");
        _search.PlaceHolder = Text("search");
        _category.SetItemText(0, Text("prototypes"));
        _category.SetItemText(1, Text("textures"));
        _remove.Text = Text("remove");
        _confirm.Text = Text("confirm");
    }

    private static string Text(string suffix) => Loc.GetString($"admin-announce-icon-picker-{suffix}");

    private void Refresh(bool preserveSelection = false)
    {
        var previousPicked = preserveSelection ? _picked : null;
        var previousText = preserveSelection ? _selection.Text ?? string.Empty : string.Empty;
        _results.Clear();
        Select(null);
        var query = _search.Text.Trim();
        if (_category.SelectedId == 1 && query.Length < 2)
        {
            _status.Text = Text("asset-hint");
            if (previousPicked != null)
                Select(new Entry(ResolvePreservedLabel(previousPicked, previousText), previousPicked));
            return;
        }

        var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var source = _category.SelectedId == 1 ? (_assets ??= ReadAssets()) : ReadPrototypes();
        var entries = source
            .Where(entry => tokens.All(token => entry.Text.Contains(token, StringComparison.OrdinalIgnoreCase)))
            .Take(ResultLimit + 1)
            .ToArray();

        _results.Add(entries.Take(ResultLimit).Select(entry => new ItemList.Item(_results)
        {
            Text = entry.Text,
            TooltipText = entry.Text,
            Metadata = entry,
        }));

        _status.Text = entries.Length switch
        {
            0 => Text("empty"),
            > ResultLimit => Text("limited"),
            _ => string.Empty,
        };

        if (previousPicked == null)
            return;

        var matchIndex = Array.FindIndex(entries, 0, Math.Min(entries.Length, ResultLimit),
            entry => entry.Icon.Equals(previousPicked));
        if (matchIndex >= 0)
        {
            _results[matchIndex].Selected = true;
            Select(entries[matchIndex]);
            return;
        }

        Select(new Entry(ResolvePreservedLabel(previousPicked, previousText), previousPicked));
    }

    private string ResolvePreservedLabel(SpriteSpecifier icon, string fallback)
    {
        return icon is SpriteSpecifier.EntityPrototype ep
            && _prototypes.TryIndex<EntityPrototype>(ep.EntityPrototypeId, out var prototype)
            ? $"{prototype.Name}  [{prototype.ID}]"
            : fallback;
    }

    private IEnumerable<Entry> ReadPrototypes()
    {
        foreach (var prototype in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (prototype.Abstract ||
                !prototype.Components.ContainsKey("Sprite") && !prototype.Components.ContainsKey("Icon"))
                continue;

            yield return new Entry($"{prototype.Name}  [{prototype.ID}]", new SpriteSpecifier.EntityPrototype(prototype.ID));
        }
    }

    private List<Entry> ReadAssets()
    {
        var entries = new List<Entry>();
        foreach (var path in _resources.ContentFindFiles(TextureRoot))
        {
            if (path.Extension != "png")
                continue;

            var directory = path.Directory;
            if (directory.Extension == "rsi")
            {
                var state = path.FilenameWithoutExtension;
                entries.Add(new Entry($"{state}  [{directory}]", new SpriteSpecifier.Rsi(directory, state)));
            }
            else if (!path.ToString().Contains(".rsi/", StringComparison.Ordinal))
            {
                entries.Add(new Entry(path.ToString(), new SpriteSpecifier.Texture(path)));
            }
        }

        return entries;
    }

    private void Select(Entry? entry)
    {
        _preview.Texture = entry?.Icon switch
        {
            SpriteSpecifier.Texture texture when _resources.TryGetResource<TextureResource>(texture.TexturePath, out var resource) =>
                resource.Texture,
            SpriteSpecifier.Rsi rsi when _resources.TryGetResource<RSIResource>(rsi.RsiPath, out var rsiResource) &&
                                         rsiResource.RSI.TryGetState(rsi.RsiState, out var state) => state.Frame0,
            SpriteSpecifier.EntityPrototype prototype => _sprites.Frame0(prototype),
            _ => null,
        };
        _picked = _preview.Texture != null ? entry?.Icon : null;
        _selection.Text = entry?.Text ?? string.Empty;
        _confirm.Disabled = _picked == null;
    }

    private void Finish(SpriteSpecifier? sprite)
    {
        OnPicked?.Invoke(sprite);
        Close();
    }

    private sealed record Entry(string Text, SpriteSpecifier Icon);
}
