
namespace Content.Arcane.Shared.GuardShepherd;

/// <summary>
/// Stores the selected pose independently of the shepherd's movement and position.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(GuardShepherdSittingSystem))]
public sealed partial class GuardShepherdSittingComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Sitting;
}
