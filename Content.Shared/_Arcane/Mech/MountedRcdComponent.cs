using Robust.Shared.GameStates;

namespace Content.Shared._Arcane.Mech;

[RegisterComponent, NetworkedComponent]
public sealed partial class MountedRcdComponent : Component
{
    // Operations remain tied to the exact blueprint revision, including a change away and back.
    public uint BlueprintRevision;
}
