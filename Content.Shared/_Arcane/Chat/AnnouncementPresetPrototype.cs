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

    [DataField(required: true)]
    public LocId Badge { get; private set; }

    [DataField(required: true)]
    public Color Accent { get; private set; }

    [DataField]
    public int Order { get; private set; }

    public static ProtoId<AnnouncementPresetPrototype> DefaultFor(AnnouncementKind kind) => kind switch
    {
        AnnouncementKind.StationAlert => new(nameof(AnnouncementKind.Priority)),
        AnnouncementKind.Evacuation => new(nameof(AnnouncementKind.Station)),
        _ => new(kind.ToString()),
    };
}
