using Content.Arcane.Common.PDA;

namespace Content.Arcane.Shared.PDA;

/// <summary>
/// Colored look of a PDA. The id is the PDA entity prototype; PDAs without a skin use their closest parent's.
/// </summary>
[Prototype]
public sealed partial class PdaSkinPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// RSI with the skin states.
    /// </summary>
    [DataField]
    public ResPath Sprite = new("/Textures/_Arcane/Objects/Devices/pda.rsi");

    /// <summary>
    /// Base chassis sprite state in <see cref="Sprite"/>.
    /// </summary>
    [DataField]
    public string BaseState = "pda_base";

    /// <summary>
    /// Optional tint color applied to the base chassis layer.
    /// </summary>
    [DataField]
    public Color? BaseColor;

    /// <summary>
    /// Layers drawn over the base, below the screen.
    /// </summary>
    [DataField]
    public List<PdaSkinLayer> Layers = new();

    /// <summary>
    /// Overrides the PDA interface border colors.
    /// </summary>
    [DataField]
    public Color? BorderColor;

    /// <summary>
    /// Legacy accent color mapped onto the vertical bezel stripe.
    /// </summary>
    [DataField]
    public Color? AccentColor;

    /// <summary>
    /// When false, applies only UI border/screen theming and lets sprite lookup continue to parent skins.
    /// </summary>
    [DataField]
    public bool ApplySprite = true;

    /// <summary>
    /// Optional vertical bezel stripe hex override; empty string clears an inherited stripe.
    /// </summary>
    [DataField]
    public string? AccentVColor;

    /// <summary>
    /// Optional horizontal bezel stripe hex override; empty string clears an inherited stripe.
    /// </summary>
    [DataField]
    public string? AccentHColor;

    /// <summary>
    /// Optional top and bottom bezel cap hex override; empty string clears an inherited cap.
    /// </summary>
    [DataField]
    public string? AccentEdgeColor;

    /// <summary>
    /// Optional CRT interior screen color hex override; empty string clears an inherited override.
    /// </summary>
    [DataField]
    public string? InterfaceColor;

    /// <summary>
    /// Optional explicit phosphor label hex color; keeps <see cref="InterfaceColor"/> as a dark screen background.
    /// </summary>
    [DataField]
    public string? TextColor;

    /// <summary>
    /// Optional bezel accent overlay stripes; an empty list clears inherited overlays.
    /// </summary>
    [DataField]
    public List<PdaAccentOverlay>? AccentOverlays;

    /// <summary>
    /// Whether this prototype defines at least one PDA window border or interior theme override.
    /// </summary>
    public bool HasBorderTheme =>
        BorderColor is not null
        || AccentColor is not null
        || AccentVColor is not null
        || AccentHColor is not null
        || AccentEdgeColor is not null
        || InterfaceColor is not null
        || TextColor is not null
        || AccentOverlays is not null;
}

/// <summary>
/// Sprite overlay layer definition for a <see cref="PdaSkinPrototype"/>.
/// </summary>
[DataDefinition]
public sealed partial class PdaSkinLayer
{
    /// <summary>
    /// RSI state name for this skin layer.
    /// </summary>
    [DataField(required: true)]
    public string State = string.Empty;

    /// <summary>
    /// Optional layer tint color.
    /// </summary>
    [DataField]
    public Color? Color;
}
