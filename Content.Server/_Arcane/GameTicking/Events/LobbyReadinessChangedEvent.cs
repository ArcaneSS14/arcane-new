namespace Content.Server._Arcane.GameTicking.Events;

/// <summary>
/// The server has changed a lobby player's readiness.
/// </summary>
[ByRefEvent]
public readonly record struct LobbyReadinessChangedEvent;
