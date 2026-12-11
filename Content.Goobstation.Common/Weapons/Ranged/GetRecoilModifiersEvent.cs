// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Common.Weapons.Ranged;

[ByRefEvent]
public record struct GetRecoilModifiersEvent(EntityUid Gun, EntityUid User, float Modifier = 1f, Angle FlatAngle = default); // Arcane-Edit: multiplier only > multiplier and flat angle
