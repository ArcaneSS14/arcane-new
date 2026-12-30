using Content.Shared.DoAfter;
using Robust.Shared.Audio;

namespace Content.Arcane.Shared.Power;

/// <summary>
/// Manually charges a held item's built-in or inserted battery.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ManualBatteryRechargeComponent : Component
{
    /// <summary>
    /// Absolute charge gained per completed cycle. Mutually exclusive with ChargeFractionPerCycle.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float? ChargePerCycle;

    /// <summary>
    /// Fraction of the battery's maximum charge gained per completed cycle, in (0, 1].
    /// Mutually exclusive with ChargePerCycle.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float? ChargeFractionPerCycle;

    /// <summary>
    /// The duration of one recharge cycle, which must be positive.
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public TimeSpan Duration;

    /// <summary>
    /// Repeat completed recharge cycles until the battery is full or the action is cancelled.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool RepeatUntilFull;

    /// <summary>
    /// Cancel an ongoing cycle when movement exceeds the native DoAfter threshold.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool BreakOnMove = true;

    /// <summary>
    /// Cancel an ongoing cycle when incoming damage reaches the native DoAfter threshold.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool BreakOnDamage = true;

    /// <summary>
    /// Cancel an ongoing cycle when this item fires a shot. Dry fire does not count.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool BreakOnShoot = true;

    /// <summary>
    /// Optional sound played when a cycle successfully adds charge.
    /// </summary>
    [DataField, AutoNetworkedField]
    public SoundSpecifier? RechargeSound;
}

[Serializable, NetSerializable]
public sealed partial class ManualBatteryRechargeDoAfterEvent : DoAfterEvent
{
    /// <summary>
    /// Identity of the battery at the start of the cycle, so progress cannot transfer to a replacement.
    /// </summary>
    [DataField]
    public NetEntity Battery;

    public ManualBatteryRechargeDoAfterEvent() { }

    public ManualBatteryRechargeDoAfterEvent(NetEntity battery)
    {
        Battery = battery;
    }

    public override DoAfterEvent Clone() => new ManualBatteryRechargeDoAfterEvent(Battery);
}
