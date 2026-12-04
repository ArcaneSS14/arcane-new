// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Arcane.Shared.Surgery;

/// <summary>
/// Adds Arcane tool readiness checks without replacing the medical system's step subscription.
/// </summary>
[RegisterComponent]
public sealed partial class SurgeryToolValidationComponent : Component;
