namespace Content.Server._Arcane.GameTicking;

/// <summary>
/// Marks an observer mind created instead of admitting a player to a full D-class job.
/// Its profile name does not represent a played life.
/// </summary>
[RegisterComponent]
public sealed partial class DeferredJobObserverComponent : Component;
