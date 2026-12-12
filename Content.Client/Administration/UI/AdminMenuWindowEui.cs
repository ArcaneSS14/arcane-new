using Content.Client.Eui;
using Content.Shared.Administration;
using Content.Shared.Eui;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

using Content.Shared.Chat; // Arcane

namespace Content.Client.Administration.UI
{
    public sealed class AdminAnnounceEui : BaseEui
    {
        private readonly AdminAnnounceWindow _window;

        public AdminAnnounceEui()
        {
            _window = new AdminAnnounceWindow();
            _window.OnClose += () => SendMessage(new CloseEuiMessage());
            _window.AnnounceButton.OnPressed += AnnounceButtonOnOnPressed;
        }

        private void AnnounceButtonOnOnPressed(BaseButton.ButtonEventArgs obj)
        {
            SendMessage(new AdminAnnounceEuiMsg.DoAnnounce
            {
                Announcement = Rope.Collapse(_window.Announcement.TextRope),
                Announcer =  _window.Announcer.Text,
                AnnounceType =  (AdminAnnounceType) (_window.AnnounceMethod.SelectedMetadata ?? AdminAnnounceType.Station),
                CloseAfter = !_window.KeepWindowOpen.Pressed,
                // Arcane-Start
                Compact = _window.CompactAnnouncement,
                CompactHeadingColor = _window.CompactHeadingColor,
                CompactBodyColor = _window.CompactBodyColor,
                ColorOverride = _window.AnnouncementColor,
                Preset = _window.AnnouncementPreset,
                Badge = _window.AnnouncementBadgeText,
                Thumbnail = _window.AnnouncementLargeThumbnail,
                SmallThumbnail = _window.AnnouncementSmallThumbnail,
                IconMode = AnnouncementIconMode.Independent,
                FrameIcon = _window.FrameAnnouncementIcon,
                // Arcane-End
            });

        }

        public override void Opened()
        {
            _window.OpenCentered();
        }

        public override void Closed()
        {
            _window.Close();
        }
    }
}
