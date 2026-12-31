// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Audio;

namespace Content.Trauma.Common.Weapons.AmmoSelector;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)] // Arcane-Edit: Restore mode-specific local provider data on state application.
public sealed partial class AmmoSelectorComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<ProtoId<SelectableAmmoPrototype>> Prototypes = new();

    [DataField, AutoNetworkedField]
    public ProtoId<SelectableAmmoPrototype>? CurrentlySelected;

    [DataField]
    public SoundSpecifier? SoundSelect = new SoundPathSpecifier("/Audio/Weapons/Guns/Misc/selector.ogg");

    // Arcane-Start
    /// <summary>
    /// Whether using the item in hand cycles through its available ammunition modes.
    /// </summary>
    [DataField]
    public bool CycleOnUse;
    // Arcane-End
}
