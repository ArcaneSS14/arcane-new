// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Arcane.Shared.Weapons.Ranged.M82;

/// <summary>
/// Provides the wielded M82 scope. The server owns the association with its current viewer.
/// </summary>
[RegisterComponent]
public sealed partial class ArcaneAimComponent : Component
{
    [DataField(required: true)]
    public float Offset;

    [DataField]
    public float PvsIncrease;

    [ViewVariables]
    public EntityUid? Viewer;
}
