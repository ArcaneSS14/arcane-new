using Robust.Shared.Player;

namespace Content.Server._Arcane.Administration;

/// <summary>
/// Raised after an online session's punishment bans have changed.
/// </summary>
[ByRefEvent]
public readonly record struct PlayerPunishmentBansChangedEvent(ICommonSession Session);
