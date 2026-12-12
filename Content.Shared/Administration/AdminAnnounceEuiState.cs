using Content.Shared.Eui;
using Robust.Shared.Serialization;

// Arcane-Start
using Content.Shared.Chat;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
// Arcane-End

namespace Content.Shared.Administration
{
    public enum AdminAnnounceType
    {
        Station,
        Server,
    }

    [Serializable, NetSerializable]
    public sealed class AdminAnnounceEuiState : EuiStateBase
    {
    }

    public static class AdminAnnounceEuiMsg
    {
        [Serializable, NetSerializable]
        public sealed class DoAnnounce : EuiMessageBase
        {
            public bool CloseAfter;
            public string Announcer = default!;
            public string Announcement = default!;
            public AdminAnnounceType AnnounceType;
            // Arcane-Start
            public Color? ColorOverride;
            public bool Compact;
            public Color? CompactHeadingColor;
            public Color? CompactBodyColor;
            public ProtoId<AnnouncementPresetPrototype>? Preset;
            public string? Badge;
            public SpriteSpecifier? Thumbnail;
            public SpriteSpecifier? SmallThumbnail;
            public AnnouncementIconMode IconMode;
            public bool FrameIcon;
            // Arcane-End
        }
    }
}
