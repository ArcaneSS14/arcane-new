using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Arcane.Weapons.Ranged;

/// <summary>
/// Predictable input state shared by the two guns, not ammunition or recoil state.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class PairedGunInputComponent : Component
{
    [AutoNetworkedField]
    public EntityUid? LastGun;

    [AutoNetworkedField]
    public EntityUid? BurstGun;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan NextFire;

    [AutoNetworkedField]
    public bool TriggerHeld;

    [AutoNetworkedField]
    public bool RequiresRelease;
}
