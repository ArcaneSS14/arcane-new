using System.Linq;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Arcane.Client.Chat.RpBinder;

internal enum RpIconSource
{
    Interface,
    Entity,
    Rsi,
}

/// <summary>
/// Icon identity and display text. Textures are resolved only for visible results.
/// </summary>
internal readonly record struct RpIconChoice(string Name, string Value, string? State = null)
{
    internal RpIcon CreateIcon(RpIconSource source) => new()
    {
        Kind = source switch
        {
            RpIconSource.Entity => "entity",
            RpIconSource.Rsi => "rsi",
            _ => "texture",
        },
        Value = Value,
        State = State,
    };
}

public sealed partial class RpBinderController
{
    private RpIconChoice[]? _interfaceIconCatalogue;
    private RpIconChoice[]? _rsiIconCatalogue;
    private RpIconChoice[]? _entityIconCatalogue;
    private string? _entityIconCulture;

    public override void Initialize()
    {
        base.Initialize();
        // Both the controller and the prototype manager live for the client process.
        _prototypes.PrototypesReloaded += OnIconPrototypesReloaded;
    }

    private void OnIconPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            _entityIconCatalogue = null;
        if (args.WasModified<DepartmentPrototype>() || args.WasModified<JobPrototype>() || args.WasModified<JobIconPrototype>())
        {
            _departmentPrototypesDirty = true;
            _nextDepartmentRefresh = default;
        }
    }

    internal IReadOnlyList<RpIconChoice> GetIconCatalogue(RpIconSource source)
    {
        if (source == RpIconSource.Entity)
        {
            var culture = _loc.DefaultCulture;
            if (_entityIconCatalogue == null || _entityIconCulture != culture?.Name)
            {
                _entityIconCulture = culture?.Name;
                var comparer = culture == null ? StringComparer.OrdinalIgnoreCase : StringComparer.Create(culture, true);
                _entityIconCatalogue = _prototypes.EnumeratePrototypes<EntityPrototype>()
                    .Where(entity => !entity.Abstract && !entity.HideSpawnMenu && entity.Components.ContainsKey("Sprite") &&
                                     RpBinderData.ValidText(entity.ID, 256))
                    .Select(entity => new RpIconChoice(string.IsNullOrWhiteSpace(entity.Name) ? entity.ID : entity.Name, entity.ID))
                    .OrderBy(choice => choice.Name, comparer)
                    .ThenBy(choice => choice.Value, StringComparer.Ordinal)
                    .ToArray();
            }

            return _entityIconCatalogue;
        }

        if (_interfaceIconCatalogue == null || _rsiIconCatalogue == null)
            LoadInterfaceIconCatalogues();

        return (source == RpIconSource.Rsi ? _rsiIconCatalogue : _interfaceIconCatalogue) ?? [];
    }

    private void LoadInterfaceIconCatalogues()
    {
        var textures = new List<RpIconChoice>();
        var states = new List<RpIconChoice>();
        foreach (var path in _resources.ContentFindFiles(new ResPath("/Textures/Interface")))
        {
            if (path.Extension != "png")
                continue;

            var name = path.FilenameWithoutExtension;
            if (path.Directory.Extension == "rsi")
            {
                var directory = path.Directory.ToString();
                if (RpBinderData.ValidText(directory, 256) && name.Length > 0 && RpBinderData.ValidText(name, 96))
                    states.Add(new RpIconChoice($"{path.Directory.FilenameWithoutExtension} · {name}", directory, name));
            }
            else
            {
                var texture = path.ToString();
                if (RpBinderData.ValidText(texture, 256))
                    textures.Add(new RpIconChoice(name, texture));
            }
        }

        _interfaceIconCatalogue = Ordered(textures);
        _rsiIconCatalogue = Ordered(states);

        static RpIconChoice[] Ordered(List<RpIconChoice> choices) => choices
            .OrderBy(choice => choice.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(choice => choice.Value, StringComparer.Ordinal)
            .ToArray();
    }
}
