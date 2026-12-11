namespace Content.Shared.Mining;

/// <summary>Contributes scanner coverage from equipment outside the viewer's inventory.</summary>
[ByRefEvent]
public record struct MiningScannerExternalRangeEvent
{
    public float Range { get; private set; }

    public void Include(float range) => Range = MathF.Max(Range, range);
}
