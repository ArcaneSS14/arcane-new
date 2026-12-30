using Content.Trauma.Common.Weapons.AmmoSelector;
using Robust.Shared.Audio;

namespace Content.Arcane.Client.Weapons.Ranged;

/// <summary>
/// Optional charge overlays and mode-switch presentation on ammunition selector weapons.
/// </summary>
[RegisterComponent]
public sealed partial class AmmoSelectorMagazineOverlayComponent : Component
{
    /// <summary>
    /// Highest charge step with a held overlay, or null to leave these visuals unchanged.
    /// </summary>
    [DataField]
    public int? ChargeVisualMaxStep;

    /// <summary>
    /// Worn slots sharing the same charge overlay geometry.
    /// </summary>
    [DataField]
    public HashSet<string> EquippedChargeSlots = new();

    /// <summary>
    /// Cover the normal indicator with shaded housing before showing a blinking empty overlay.
    /// </summary>
    [DataField]
    public bool ChargeZeroUnderlay;

    /// <summary>
    /// Tint nonempty charge indicators with the selected ammunition color.
    /// </summary>
    [DataField]
    public bool TintChargeFromAmmoSelection;

    /// <summary>
    /// RSI prefix for the optional cosmetic transition driven by the existing mode switch delay.
    /// </summary>
    [DataField]
    public string? SwitchAnimationPrefix;

    /// <summary>
    /// Sound played at the start of the cosmetic switch.
    /// </summary>
    [DataField]
    public SoundSpecifier? SwitchStartSound;

    /// <summary>
    /// Sound played during the second phase of the cosmetic switch.
    /// </summary>
    [DataField]
    public SoundSpecifier? SwitchEndSound;

    /// <summary>
    /// Optional additional sounds when entering specific ammunition modes.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<SelectableAmmoPrototype>, SoundSpecifier> SwitchEnterSounds = new();

    /// <summary>
    /// Optional additional sounds when leaving specific ammunition modes.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<SelectableAmmoPrototype>, SoundSpecifier> SwitchExitSounds = new();

    public string? ChargeVisualState;
    public Color ChargeVisualColor = Color.White;
    public string? PreviousSwitchSelection;
    public bool SwitchAnimating;
}
