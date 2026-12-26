namespace Content.Arcane.Common.Blob;

/// <summary>
/// Marks the winning grid for the final blob takeover visual.
/// </summary>
[ByRefEvent]
public readonly record struct BlobVictoryCaptureEvent(Color Color);
