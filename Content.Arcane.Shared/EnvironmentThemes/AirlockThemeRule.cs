namespace Content.Arcane.Shared.EnvironmentThemes;

/// <summary>
/// Themed body and effects for an airlock's current native (including painted) atlas.
/// </summary>
[DataDefinition]
public sealed partial class AirlockThemeRule
{
    /// <summary>
    /// Native body atlas relative to Textures.
    /// </summary>
    [DataField(required: true)]
    public ResPath SourceBodyRsi;

    /// <summary>
    /// Replacement body atlas relative to Textures.
    /// </summary>
    [DataField(required: true)]
    public ResPath TargetBodyRsi;

    /// <summary>
    /// Replacement atlas for keyed effect layers.
    /// </summary>
    [DataField(required: true)]
    public ResPath TargetEffectsRsi;

    /// <summary>
    /// Preserves the native welded overlay; false uses the themed effect atlas.
    /// </summary>
    [DataField]
    public bool KeepNativeWelded = true;

    /// <summary>
    /// Optional exposed maintenance-panel state while the door is closed.
    /// </summary>
    [DataField]
    public string? ClosedPanelSpriteState;
}
