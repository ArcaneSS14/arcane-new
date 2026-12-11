namespace Content.Trauma.Shared.Body.Chips;

[RegisterComponent, NetworkedComponent]
public sealed partial class ImplantedContainerOnlyComponent : Component
{
    [DataField(required: true)] public List<string> ContainerIds = new();
}
