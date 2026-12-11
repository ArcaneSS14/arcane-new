namespace Content.Arcane.Shared.Construction;

/// <summary>
/// A general-purpose engineering tool that can also stand in for a surgical instrument.
/// This exception only applies to engineering ToolUse requests, not surgery steps.
/// </summary>
[RegisterComponent]
public sealed partial class DualUseEngineeringToolComponent : Component;
