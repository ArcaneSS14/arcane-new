using Robust.Shared.GameStates;

namespace Content.Shared.Body;

/// <summary>
/// An installed device rather than tissue; exclude it from anatomical and damage queries.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class AuxiliaryOrganComponent : Component;
