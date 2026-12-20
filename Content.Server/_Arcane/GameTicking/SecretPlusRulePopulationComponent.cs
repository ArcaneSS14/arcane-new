namespace Content.Server._Arcane.GameTicking;

/// <summary>
/// Rechecks population when a delayed rule selected by Secret+ actually activates.
/// </summary>
[RegisterComponent]
public sealed partial class SecretPlusRulePopulationComponent : Component
{
    public int MinimumPlayers;
    public bool UseEffectiveReadiness;
    public EntityUid? Scheduler;
    public float ChaosCost;
}
