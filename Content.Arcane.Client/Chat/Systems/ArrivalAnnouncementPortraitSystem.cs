using Content.Arcane.Client.Chat.UI;
using Content.Client.Administration.UI;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Arcane.Client.Chat.Systems;

/// <summary>
/// Registers Arcane announcement controls with the base chat and announcement editor.
/// </summary>
public sealed partial class ArrivalAnnouncementPortraitSystem : EntitySystem
{
    private static readonly Func<ArrivalPortraitSnapshot, Color, bool, Control> PortraitFactory =
        static (portrait, accent, frameIcon) => new ArrivalAnnouncementPortrait(portrait, accent, frameIcon);

    private static readonly Func<Action<SpriteSpecifier?>, BaseWindow> IconPickerFactory = static picked =>
    {
        var picker = new AnnouncementSpritePicker();
        picker.OnPicked += picked;
        return picker;
    };

    public override void Initialize()
    {
        base.Initialize();
        ChatBox.ArrivalPortraitFactory = PortraitFactory;
        AdminAnnounceWindow.AnnouncementIconPickerFactory = IconPickerFactory;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        if (object.Equals(ChatBox.ArrivalPortraitFactory, PortraitFactory))
            ChatBox.ArrivalPortraitFactory = null;
        if (object.Equals(AdminAnnounceWindow.AnnouncementIconPickerFactory, IconPickerFactory))
            AdminAnnounceWindow.AnnouncementIconPickerFactory = null;
    }
}
