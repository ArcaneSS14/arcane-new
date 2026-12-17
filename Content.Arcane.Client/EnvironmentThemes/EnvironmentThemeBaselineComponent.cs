using Content.Client.IconSmoothing;
using Robust.Client.Animations;

namespace Content.Arcane.Client.EnvironmentThemes;

/// <summary>
/// Native presentation captured before the first theme mutation. Layer keys survive overlay insertion/removal.
/// </summary>
[RegisterComponent]
public sealed partial class EnvironmentThemeBaselineComponent : Component
{
    public RSI? NativeBaseRsi;
    public ResPath? NativeBaseRsiPath;
    public readonly Dictionary<object, RSI?> OriginalKeyedLayerRsis = [];
    public readonly List<(SpriteComponent.Layer Layer, RSI? OriginalRsi)> OriginalPinnedUnnamedLayers = [];
    public ISpriteSmoothState[]? NativeSmoothStates;
    public bool HasOriginalClosedPanelState;
    public string? OriginalClosedPanelState;
    public bool? OriginalGranularLayersRendering;
    public readonly Dictionary<SpriteComponent.Layer, LayerRenderingStrategy> OriginalLayerStrategies = [];
    internal readonly List<ThemedDoorFlickTrack> DoorAnimationTracks = [];
    internal readonly Dictionary<Animation, TimeSpan> NativeDoorAnimationLengths = [];
    public int AppliedGeneration = -1;
}
