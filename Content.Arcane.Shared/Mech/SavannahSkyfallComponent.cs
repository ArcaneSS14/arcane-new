using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Mech;

public sealed partial class SavannahSkyfallActionEvent : InstantActionEvent;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true), AutoGenerateComponentPause]
public sealed partial class SavannahSkyfallComponent : Component
{
    [DataField]
    public EntProtoId ActionPrototype = "ArcaneActionSavannahSkyfall";

    [DataField]
    public TimeSpan ChargeTime = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan FlightTime = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(60);

    [DataField]
    public float AirSpeedMultiplier = 2f;

    [AutoNetworkedField]
    public bool Airborne;

    public bool CollisionWasAirborne;
    public bool Charging;
    public bool PoseSet;
    public EntityUid? Action;
    public EntityUid? LaunchGrid;
    public EntityCoordinates LastLanding;

    [AutoPausedField]
    public TimeSpan ChargeStartedAt;

    [AutoPausedField]
    public TimeSpan LandsAt;

    [AutoPausedField]
    public TimeSpan ReadyAt;
}
