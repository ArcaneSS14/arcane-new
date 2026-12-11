using Content.Goobstation.UIKit.UserInterface.Controls;
using Content.Shared.Chat;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.Chat.UI;

/// <summary>
/// Shares the player-facing card presentation with the local announcement editor preview.
/// </summary>
internal static class AnnouncementCardPresentation
{
    public static readonly Color BodyColor = Color.FromHex("#E1E9F5");

    public static void AddHeading(FormattedMessage message, string heading, Color accent, bool urgent = false)
    {
        var escaped = FormattedMessage.EscapeText(SingleLine(heading));
        message.PushColor(AnnouncementCardStyle.Heading(accent));
        // Measure the break with the larger font so the striped band fits the full heading.
        message.AddMarkupOrThrow(urgent ? $"[bold size=16]{escaped}\n[/bold]" : $"[bold]{escaped}[/bold]");
        message.Pop();
        if (!urgent)
            message.AddText("\n");
    }

    public static string SingleLine(string text) => text.Replace('\r', ' ').Replace('\n', ' ');

    /// <summary>
    /// Resolves the selected preset's emblem from bundled game assets, without sending it over the network.
    /// </summary>
    public static Texture? GetIcon(IResourceCache resources, string preset)
    {
        var rsiState = preset switch
        {
            "Syndicate" => "Syndicate",
            "Silicon" => "StationAi",
            _ => null,
        };

        if (rsiState != null)
        {
            var rsiPath = new ResPath("/Textures/Interface/Misc/job_icons.rsi");
            return resources.TryGetResource<RSIResource>(rsiPath, out var rsi)
                   && rsi.RSI.TryGetState(rsiState, out var state)
                ? state.Frame0
                : null;
        }

        var path = preset switch
        {
            "Station" => "/Textures/Interface/VerbIcons/signal.svg.192dpi.png",
            "CentralCommand" => "/Textures/Interface/examine-star.png",
            "Event" => "/Textures/Interface/VerbIcons/clock.svg.192dpi.png",
            "Priority" => "/Textures/Interface/VerbIcons/smite.svg.192dpi.png",
            "Server" => "/Textures/Interface/VerbIcons/debug.svg.192dpi.png",
            _ => "/Textures/_Arcane/Interface/AdminMenu/announcement.png",
        };

        return resources.TryGetResource<TextureResource>(new ResPath(path), out var resource)
            ? resource.Texture
            : null;
    }

    /// <summary>
    /// Maps the stock or picked icon to the same media slots in chat and in the draft preview.
    /// </summary>
    public static (Control? Portrait, Texture? Icon, bool Large) ResolveMedia(
        AnnouncementIconMode mode, Texture? picked, Texture? stock, Color accent, bool frameIcon)
    {
        switch (mode)
        {
            case AnnouncementIconMode.None:
                return (null, null, false);
            case AnnouncementIconMode.Small:
                return (null, picked ?? stock, false);
            case AnnouncementIconMode.Large:
                var large = picked ?? stock;
                return (large == null ? null : CreateThumbnail(large, accent, frameIcon), large, true);
            default:
                return (picked == null ? null : CreateThumbnail(picked, accent, frameIcon), stock, false);
        }
    }

    public static PanelContainer CreateThumbnail(Texture texture, Color accent, bool frameIcon)
    {
        var tile = new PanelContainer
        {
            MouseFilter = Control.MouseFilterMode.Ignore,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = frameIcon ? AnnouncementCardStyle.IconBackground(accent) : Color.Transparent,
                BorderColor = frameIcon ? AnnouncementCardStyle.IconBorder(accent) : Color.Transparent,
                BorderThickness = new Thickness(1),
            },
        };
        tile.AddChild(new TextureRect
        {
            Texture = texture,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(4),
            MouseFilter = Control.MouseFilterMode.Ignore,
        });
        return tile;
    }
}
