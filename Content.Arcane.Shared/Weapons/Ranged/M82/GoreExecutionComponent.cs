// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Arcane.Shared.Weapons.Ranged.M82;

/// <summary>
/// Lets an administrator arm a single event-rifle shot. No permission is transferred with the item.
/// </summary>
[RegisterComponent]
public sealed partial class GoreExecutionComponent : Component
{
    [ViewVariables]
    public EntityUid? ArmedBy;

    [ViewVariables]
    public EntityUid? Action;
}
