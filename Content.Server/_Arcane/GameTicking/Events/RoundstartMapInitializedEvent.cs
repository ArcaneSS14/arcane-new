// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Map;

namespace Content.Server.GameTicking;

/// <summary>
/// Raised after the starting map and its contents have initialized, before player spawning.
/// </summary>
[ByRefEvent]
public readonly record struct RoundstartMapInitializedEvent(MapId Map);
