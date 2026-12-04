namespace Content.Arcane.Common.Antagonists;

/// <summary>Allows Arcane's sacrifice outcome to preserve the victim instead of gibbing it.</summary>
[ByRefEvent]
public struct PreserveHereticVictimEvent
{
    public bool Handled;
}

[RegisterComponent]
public sealed partial class HereticSacrificedComponent : Component;
