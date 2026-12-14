using Robust.Shared.GameStates;

namespace Content.Arcane.Common.Medical.Heart;

/// <summary>
/// Lifts the soft critical slowdown while a cybernetic heart stabilizes the body.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CyberneticHeartStabilizedComponent : Component { }
