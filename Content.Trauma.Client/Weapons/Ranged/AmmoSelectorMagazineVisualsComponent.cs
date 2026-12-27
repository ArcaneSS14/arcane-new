// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Common.Weapons.AmmoSelector;

using Robust.Shared.Audio; // Arcane

namespace Content.Trauma.Client.Weapons.Ranged;

/// <summary>
/// Provides magazine visuals for different ammo selector settings.
/// </summary>
[RegisterComponent]
public sealed partial class AmmoSelectorMagazineVisualsComponent : Component
{
    /// <summary>
    /// What RsiState we use for each selectable ammo prototype.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<ProtoId<SelectableAmmoPrototype>, string> MagStates = new();

    /// <summary>
    /// How many steps there are
    /// </summary>
    [DataField(required: true)]
    public int MagSteps;

    // Arcane-Start
    /// <summary>Optional number of charge states per mode, including the empty state.</summary>
    [DataField]
    public Dictionary<ProtoId<SelectableAmmoPrototype>, int> ModeSteps = new();

    /// <summary>Highest charge step with a held overlay, or null to leave these visuals unchanged.</summary>
    [DataField]
    public int? ChargeVisualMaxStep;

    /// <summary>Worn slots sharing the same charge overlay geometry.</summary>
    [DataField]
    public HashSet<string> EquippedChargeSlots = new();

    /// <summary>Cover the normal indicator with shaded housing before showing a blinking empty overlay.</summary>
    [DataField]
    public bool ChargeZeroUnderlay;

    /// <summary>Tint nonempty charge indicators with the selected ammo color.</summary>
    [DataField]
    public bool TintChargeFromAmmoSelection;

    public string? ChargeVisualState;
    public Color ChargeVisualColor = Color.White;
    // Arcane-End

    // Arcane-Start: Optional cosmetic transition driven by the existing mode switch delay.
    [DataField]
    public string? SwitchAnimationPrefix;

    [DataField]
    public SoundSpecifier? SwitchStartSound;

    [DataField]
    public SoundSpecifier? SwitchEndSound;

    [DataField]
    public Dictionary<ProtoId<SelectableAmmoPrototype>, SoundSpecifier> SwitchEnterSounds = new();

    [DataField]
    public Dictionary<ProtoId<SelectableAmmoPrototype>, SoundSpecifier> SwitchExitSounds = new();

    public string? PreviousSwitchSelection;
    public bool SwitchAnimating;
    // Arcane-End

    /// <summary>
    /// Should we hide when the count is 0
    /// </summary>
    [DataField]
    public bool ZeroVisible;
}
