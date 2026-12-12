using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.EUI;
using Content.Shared.Administration;
using Content.Shared.Eui;

using Content.Shared.Chat; // Arcane

namespace Content.Server.Administration.UI
{
    public sealed partial class AdminAnnounceEui : BaseEui
    {
        [Dependency] private IAdminManager _adminManager = default!;
        [Dependency] private IChatManager _chatManager = default!;
        private readonly ChatSystem _chatSystem;

        public AdminAnnounceEui()
        {
            IoCManager.InjectDependencies(this);
            _chatSystem = IoCManager.Resolve<IEntitySystemManager>().GetEntitySystem<ChatSystem>();
        }

        public override void Opened()
        {
            StateDirty();
        }

        public override EuiStateBase GetNewState()
        {
            return new AdminAnnounceEuiState();
        }

        public override void HandleMessage(EuiMessageBase msg)
        {
            base.HandleMessage(msg);

            switch (msg)
            {
                case AdminAnnounceEuiMsg.DoAnnounce doAnnounce:
                    if (!_adminManager.HasAdminFlag(Player, AdminFlags.Admin))
                    {
                        Close();
                        break;
                    }

                    // Arcane-Start
                    var text = doAnnounce.Announcement ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(text))
                        break;

                    if (doAnnounce.Compact)
                    {
                        DispatchCompactAnnouncement(doAnnounce, text);
                        StateDirty();
                        if (doAnnounce.CloseAfter)
                            Close();
                        break;
                    }

                    var colorOverride = ValidateColor(doAnnounce.ColorOverride);
                    var kind = doAnnounce.AnnounceType == AdminAnnounceType.Server ? AnnouncementKind.Server : AnnouncementKind.Custom;
                    var preset = doAnnounce.Preset is { } selected && selected.Id is { Length: > 0 and <= 80 }
                        && _announcePrototypes.TryIndex(selected, out _) ? doAnnounce.Preset : null;
                    var iconMode = doAnnounce.IconMode switch
                    {
                        AnnouncementIconMode.None => AnnouncementIconMode.None,
                        AnnouncementIconMode.Small => AnnouncementIconMode.Small,
                        AnnouncementIconMode.Large => AnnouncementIconMode.Large,
                        AnnouncementIconMode.Independent => AnnouncementIconMode.Independent,
                        _ => AnnouncementIconMode.Default,
                    };
                    var announcement = new ChatAnnouncement(
                        kind,
                        AnnouncementLine(doAnnounce.Announcer, ChatAnnouncement.MaxHeadingLength),
                        BadgeOverride: AnnouncementLine(doAnnounce.Badge, 24),
                        Thumbnail: iconMode == AnnouncementIconMode.None ? null : ValidateAnnouncementThumbnail(doAnnounce.Thumbnail),
                        AccentOverride: colorOverride,
                        Preset: preset,
                        IconMode: iconMode,
                        FrameIcon: doAnnounce.FrameIcon,
                        SmallThumbnail: iconMode == AnnouncementIconMode.Independent ? ValidateAnnouncementThumbnail(doAnnounce.SmallThumbnail) : null);
                    // Arcane-End
                    switch (doAnnounce.AnnounceType)
                    {
                        case AdminAnnounceType.Server:
                            _chatManager.DispatchServerAnnouncement(announcement, text, colorOverride, Player); // Arcane-Edit: _chatManager.DispatchServerAnnouncement(doAnnounce.Announcement, sender: Player) > _chatManager.DispatchServerAnnouncement(announcement, text, colorOverride, Player)
                            break;
                        // TODO: Per-station announcement support
                        case AdminAnnounceType.Station:
                            _chatSystem.DispatchGlobalAnnouncement(announcement, text, colorOverride: colorOverride); // Arcane-Edit: _chatSystem.DispatchGlobalAnnouncement(doAnnounce.Announcement, doAnnounce.Announcer, colorOverride: Color.Gold) > _chatSystem.DispatchGlobalAnnouncement(announcement, text, colorOverride: colorOverride)
                            break;
                    }

                    StateDirty();

                    if (doAnnounce.CloseAfter)
                        Close();

                    break;
            }
        }
    }
}
