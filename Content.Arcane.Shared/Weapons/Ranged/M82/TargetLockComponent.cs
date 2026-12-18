// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Arcane.Shared.Weapons.Ranged.M82;

/// <summary>
/// Remembers one selected character for the next shot, not a homing effect.
/// Selection and consumption are server-authoritative.
/// </summary>
[RegisterComponent]
public sealed partial class TargetLockComponent : Component
{
    [ViewVariables]
    public EntityUid? Target;

    [ViewVariables]
    public EntityUid? SelectedBy;

    [ViewVariables]
    public float Range;
}
