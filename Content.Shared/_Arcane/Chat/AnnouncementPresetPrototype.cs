using Robust.Shared.Prototypes;

namespace Content.Shared.Chat;

/// <summary>
/// Defines a localized badge and accent for automatic announcements and the admin picker.
/// </summary>
[Prototype]
public sealed partial class AnnouncementPresetPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Localization key displayed on the badge and in the preset picker.
    /// </summary>
    [DataField(required: true)]
    public LocId Badge { get; private set; }

    /// <summary>
    /// Default accent used when the announcement has no explicit color.
    /// </summary>
    [DataField(required: true)]
    public Color Accent { get; private set; }

    /// <summary>
    /// Sort order in the preset picker.
    /// </summary>
    [DataField]
    public int Order { get; private set; }

    /// <summary>
    /// Resolves the preset used when no explicit preset was selected.
    /// </summary>
    public static ProtoId<AnnouncementPresetPrototype> DefaultFor(AnnouncementKind kind) => kind switch
    {
        AnnouncementKind.StationAlert => new(nameof(AnnouncementKind.Priority)),
        AnnouncementKind.Evacuation => new(nameof(AnnouncementKind.Station)),
        _ => new(kind.ToString()),
    };
}
