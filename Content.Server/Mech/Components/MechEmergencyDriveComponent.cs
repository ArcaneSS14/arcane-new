// Arcane-Start
namespace Content.Server.Mech.Components;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class MechEmergencyDriveComponent : Component
{
    [AutoPausedField]
    public TimeSpan ExpiresAt;
}
// Arcane-End
