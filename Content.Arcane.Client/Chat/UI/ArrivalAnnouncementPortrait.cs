using System.Numerics;
using Content.Arcane.Common.Preferences;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.Goobstation.UIKit.UserInterface.Controls;
using Content.Shared.Chat;
using Content.Shared.Preferences;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Chat.UI;

/// <summary>
/// Shows a station arrival from its public appearance snapshot instead of relying on PVS.
/// Creates the preview only while the card is visible.
/// </summary>
internal sealed class ArrivalAnnouncementPortrait : PanelContainer
{
    private readonly ArrivalPortraitSnapshot _portrait;
    private readonly IPrototypeManager _prototypes = IoCManager.Resolve<IPrototypeManager>();
    private readonly ProfilePreviewSpriteView _preview;
    private bool _loaded;

    public ArrivalAnnouncementPortrait(ArrivalPortraitSnapshot portrait, Color accent, bool frameIcon)
    {
        _portrait = portrait;
        var isCaptain = portrait.Job.Id == "Captain";
        MouseFilter = MouseFilterMode.Ignore;
        RectClipContent = true;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = frameIcon ? AnnouncementCardStyle.IconBackground(accent) : Color.Transparent,
            BorderColor = frameIcon ? AnnouncementCardStyle.IconBorder(accent) : Color.Transparent,
            BorderThickness = new Thickness(1),
        };
        _preview = new ProfilePreviewSpriteView
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            MouseFilter = MouseFilterMode.Ignore,
            OverrideDirection = Direction.South,
            Scale = new Vector2(isCaptain ? 1.4f : 1.15f),
        };
        AddChild(_preview);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_loaded || !VisibleInTree)
            return;

        _loaded = true;
        if (!_prototypes.TryIndex(_portrait.Species, out _) || !_prototypes.TryIndex(_portrait.Job, out var job))
            return;

        // Only a local preview profile is constructed; no private preferences or loadouts are transmitted.
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(_portrait.Species, _portrait.Sex)
            .WithCharacterAppearance(_portrait.Appearance);
        if (_portrait.HairGradient is { } gradient)
        {
            var customization = new CharacterCustomization
            {
                HairGradientEnabled = true,
                // Avoid collection expressions: List<T> compiles to CollectionsMarshal.SetCount, forbidden in client sandbox.
                HairGradientColors = new List<Color> { gradient.RootColor, gradient.TipColor },
                HairGradientStyle = gradient.Style,
                HairGradientOffset = gradient.Offset,
            };
            profile = profile.WithCustomization(customization);
        }

        _preview.LoadPreview(profile, job);
    }

    protected override void VisibilityChanged(bool newVisible)
    {
        base.VisibilityChanged(newVisible);
        if (!newVisible && _loaded)
        {
            _preview.ClearPreview();
            _loaded = false;
        }
    }

    protected override void ExitedTree()
    {
        _loaded = false;
        base.ExitedTree();
    }
}
