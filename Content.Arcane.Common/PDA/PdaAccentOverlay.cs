namespace Content.Arcane.Common.PDA;

/// <summary>
/// Axis along which a <see cref="PdaAccentOverlay"/> stripe is positioned on the outer PDA bezel.
/// </summary>
public enum PdaAccentAxis
{
    /// <summary>
    /// Horizontal stripe running left-to-right across the PDA bezel.
    /// </summary>
    Horizontal,

    /// <summary>
    /// Vertical stripe running top-to-bottom across the PDA bezel.
    /// </summary>
    Vertical,
}

/// <summary>
/// Colored secondary accent band rendered over the PDA window bezel without affecting interior screen theming.
/// </summary>
[DataDefinition]
public sealed partial class PdaAccentOverlay
{
    /// <summary>
    /// Hex color of the accent stripe.
    /// </summary>
    [DataField(required: true)]
    public string Color = string.Empty;

    /// <summary>
    /// Orientation axis of the stripe.
    /// </summary>
    [DataField]
    public PdaAccentAxis Axis = PdaAccentAxis.Horizontal;

    /// <summary>
    /// Normalized start coordinate (0 to 1) along the perpendicular bezel span.
    /// </summary>
    [DataField]
    public float Start;

    /// <summary>
    /// Normalized end coordinate (0 to 1) along the perpendicular bezel span.
    /// </summary>
    [DataField]
    public float End = 0.5f;

    /// <summary>
    /// Optional bezel inset in UI pixels defining the band boundaries before applying <see cref="Start"/> and <see cref="End"/>.
    /// </summary>
    [DataField]
    public float? BandInset;
}
