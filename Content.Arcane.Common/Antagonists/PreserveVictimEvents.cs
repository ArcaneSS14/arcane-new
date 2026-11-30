namespace Content.Arcane.Common.Antagonists;

/// <summary>Allows Arcane's sacrifice outcome to preserve the victim instead of gibbing it.</summary>
[ByRefEvent]
public struct PreserveHereticVictimEvent
{
    public bool Handled;
}

[RegisterComponent]
public sealed partial class HereticSacrificedComponent : Component;

/// <summary>Allows Arcane's non-changeling absorption outcome to preserve the body.</summary>
[ByRefEvent]
public struct PreserveAbsorptionVictimEvent
{
    public bool Handled;
}

[RegisterComponent]
public sealed partial class ChangelingDrainedComponent : Component;
