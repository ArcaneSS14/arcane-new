namespace Content.Shared._Arcane.GameTicking.Events;

/// <summary>
/// Applies map effects after map initialization, before job planning and pre-spawn selection.
/// </summary>
[ByRefEvent]
public readonly record struct BeforeRoundstartJobPlanningEvent;
