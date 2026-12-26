namespace Content.Arcane.Shared.GuardShepherd;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(GuardShepherdGrabSystem))]
public sealed partial class GuardShepherdGrabComponent : Component
{
    [AutoNetworkedField]
    public EntityUid? ArmedAction;
}
