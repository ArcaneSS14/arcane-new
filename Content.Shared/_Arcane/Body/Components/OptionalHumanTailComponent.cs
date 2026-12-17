using Robust.Shared.Prototypes;

namespace Content.Shared.Body;

/// <summary>
/// A new human body whose optional tail has not yet been set from its first appearance.
/// </summary>
[RegisterComponent]
public sealed partial class OptionalHumanTailComponent : Component
{
    internal static readonly ProtoId<OrganCategoryPrototype> Category = "Tail";
}
