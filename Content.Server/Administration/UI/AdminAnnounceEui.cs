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
                    var text = SharedChatSystem.SanitizeAnnouncement(doAnnounce.Announcement ?? string.Empty,
                        _announceConfig.GetCVar(Content.Shared.CCVar.CCVars.ChatMaxAnnouncementLength));
                    if (text.Length == 0)
                        break;

                    Color? colorOverride = doAnnounce.ColorOverride is { R: >= 0f and <= 1f, G: >= 0f and <= 1f, B: >= 0f and <= 1f } color
                        ? color.WithAlpha(1f)
                        : null;
                    var kind = doAnnounce.AnnounceType == AdminAnnounceType.Server ? AnnouncementKind.Server : AnnouncementKind.Custom;
                    var preset = doAnnounce.Preset is { } selected && selected.Id is { Length: > 0 and <= 80 }
                        && _announcePrototypes.TryIndex(selected, out _) ? doAnnounce.Preset : null;
                    var announcement = new ChatAnnouncement(
                        kind,
                        AnnouncementLine(doAnnounce.Announcer, 80),
                        BadgeOverride: AnnouncementLine(doAnnounce.Badge, 24),
                        Thumbnail: ValidateAnnouncementThumbnail(doAnnounce.Thumbnail),
                        AccentOverride: colorOverride,
                        Preset: preset);
                    // Arcane-End
                    switch (doAnnounce.AnnounceType)
                    {
                        case AdminAnnounceType.Server:
                            _chatManager.DispatchServerAnnouncement(announcement, text, colorOverride, Player); // Arcane-Edit: optional admin-selected color
                            break;
                        // TODO: Per-station announcement support
                        case AdminAnnounceType.Station:
                            _chatSystem.DispatchGlobalAnnouncement(announcement, text, colorOverride: colorOverride); // Arcane-Edit: use preset aesthetics or the chosen color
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
