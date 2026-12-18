// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Arcane.Shared.Weapons.Ranged.M82;

/// <summary>
/// Exists on the holder only while looking through a rifle scope.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class ActiveRifleScopeComponent : Component
{
    [ViewVariables]
    public EntityUid? Source;

    [DataField, AutoNetworkedField]
    public float Offset;

    [DataField, AutoNetworkedField]
    public float PvsIncrease;
}
