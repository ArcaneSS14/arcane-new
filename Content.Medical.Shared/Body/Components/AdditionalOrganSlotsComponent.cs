using Content.Shared.Body;

namespace Content.Medical.Shared.Body;

/// <summary>
/// Adds sockets without replacing the body part's inherited anatomy.
/// </summary>
[RegisterComponent]
public sealed partial class AdditionalOrganSlotsComponent : Component
{
    [DataField(required: true)] public List<ProtoId<OrganCategoryPrototype>> Slots = new();
}
