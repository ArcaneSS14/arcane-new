// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Shared.AlertLevel;

public sealed partial class AlertLevelSystem
{
    /// <summary>
    /// Sets the station's communications console allowlist. Null keeps the normal choices.
    /// </summary>
    public void SetConsoleAlertLevels(Entity<AlertLevelComponent?> station, IEnumerable<ProtoId<AlertLevelPrototype>>? allowedLevels)
    {
        if (!Resolve(station, ref station.Comp, false))
            return;

        station.Comp.ConsoleAlertLevels = allowedLevels == null ? null : new List<ProtoId<AlertLevelPrototype>>(allowedLevels);
        Dirty(station, station.Comp);
    }

    /// <summary>
    /// Checks the console allowlist independently of alert locks, cooldowns and forced changes.
    /// </summary>
    public bool IsConsoleAlertLevelAllowed(Entity<AlertLevelComponent?> station, ProtoId<AlertLevelPrototype> level)
        => Resolve(station, ref station.Comp, false) && (station.Comp.ConsoleAlertLevels?.Contains(level) ?? true);
}
