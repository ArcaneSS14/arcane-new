// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;

namespace Content.Arcane.Shared.Weapons.Ranged.M82;

/// <summary>
/// Toggles the held rifle's scope.
/// </summary>
public sealed partial class ArcaneAimActionEvent : InstantActionEvent;

/// <summary>
/// Selects a character for the next shot only.
/// </summary>
public sealed partial class ArcaneTargetLockSelectEvent : EntityTargetActionEvent;

/// <summary>
/// Requests the server-only event execution mode.
/// </summary>
public sealed partial class ArcaneGoreExecutionActionEvent : InstantActionEvent;
