using Content.Arcane.Common.PDA; // Arcane

namespace Content.Client.PDA;

/// <summary>
/// Used for specifying the pda windows border colors
/// </summary>
[RegisterComponent]
public sealed partial class PdaBorderColorComponent : Component
{
    [DataField("borderColor", required: true)]
    public string? BorderColor;


    [DataField("accentHColor")]
    public string? AccentHColor;


    [DataField("accentVColor")]
    public string? AccentVColor;

    // Arcane-Start
    /// <summary>
    /// Optional color applied to top and bottom bezel edge caps.
    /// </summary>
    [DataField("accentEdgeColor")]
    public string? AccentEdgeColor;

    /// <summary>
    /// Screen theme hex color. When set, used instead of bezel colors to derive interior CRT colors.
    /// </summary>
    [DataField("interfaceColor")]
    public string? InterfaceColor;

    /// <summary>
    /// Optional phosphor label color. Keeps <see cref="InterfaceColor"/> as a dark screen background.
    /// </summary>
    [DataField("textColor")]
    public string? TextColor;

    /// <summary>
    /// Secondary decorative stripes rendered over the PDA window bezel.
    /// </summary>
    [DataField("accentOverlays")]
    public List<PdaAccentOverlay> AccentOverlays = [];
    // Arcane-End
}
