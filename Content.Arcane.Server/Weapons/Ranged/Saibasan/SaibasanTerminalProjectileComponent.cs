namespace Content.Arcane.Server.Weapons.Ranged.Saibasan;

/// <summary>
/// Delivers a single payload when a modular energy projectile stops.
/// </summary>
[RegisterComponent]
[Access(typeof(SaibasanTerminalProjectileSystem))]
public sealed partial class SaibasanTerminalProjectileComponent : Component
{
    /// <summary>
    /// Entity spawned at the final impact or range-out position.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Payload;

    /// <summary>
    /// Optional native trigger invoked on the payload immediately after spawning it.
    /// </summary>
    [DataField]
    public string? PayloadTriggerKey;

    /// <summary>
    /// If configured, a hit on a mob's body (including a dead body) triggers this key on the projectile instead of deploying its payload.
    /// </summary>
    [DataField]
    public string? TargetHitKey;

    /// <summary>
    /// Prevents multiple impact or expiration paths from deploying the same payload.
    /// </summary>
    public bool Resolved;
}
