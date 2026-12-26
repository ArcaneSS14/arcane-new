namespace Content.Arcane.Common.Surgery;

/// <summary>Body-specific duration adjustment for native knockdown and paralysis.</summary>
[ByRefEvent]
public record struct ParalysisDurationModifierEvent(float Multiplier = 1f);
