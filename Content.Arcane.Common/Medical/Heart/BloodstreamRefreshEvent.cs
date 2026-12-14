namespace Content.Arcane.Common.Medical.Heart;

/// <summary>Raised after normal blood replenishment and before bleeding is applied.</summary>
[ByRefEvent]
public readonly record struct BloodstreamRefreshEvent;
