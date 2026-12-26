namespace Content.Arcane.Shared.Construction;

/// <summary>A board for a structure that is neither a machine nor a computer.</summary>
[RegisterComponent]
public sealed partial class FlatpackableBoardComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Prototype;
}
