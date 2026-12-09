using Content.Arcane.Client.Chat.UI;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared.Chat;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.Chat.Systems;

/// <summary>
/// Registers the client factory for station arrival portrait controls on <see cref="ChatBox"/>.
/// </summary>
public sealed class ArrivalAnnouncementPortraitSystem : EntitySystem
{
    private static readonly Func<ArrivalPortraitSnapshot, Color, Control> PortraitFactory =
        static (portrait, accent) => new ArrivalAnnouncementPortrait(portrait, accent);

    public override void Initialize()
    {
        base.Initialize();
        ChatBox.ArrivalPortraitFactory = PortraitFactory;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        if (object.Equals(ChatBox.ArrivalPortraitFactory, PortraitFactory))
            ChatBox.ArrivalPortraitFactory = null;
    }
}
