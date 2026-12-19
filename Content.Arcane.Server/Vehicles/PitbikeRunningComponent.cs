namespace Content.Arcane.Server.Vehicles;

/// <summary>

/// Only running engines are updated. Paused entities don't burn fuel.

/// </summary>
[RegisterComponent]
public sealed partial class PitbikeRunningComponent : Component
{
    public float UntilPulse = 1f;
    public bool Moving;
}
