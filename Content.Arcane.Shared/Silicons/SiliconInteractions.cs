using Content.Shared.Actions;
using Content.Shared.Humanoid;
using Content.Shared.Silicons.Borgs;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Silicons;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SiliconInteractableComponent : Component
{
    [DataField, AutoNetworkedField] public Sex Sex = Sex.Male;
    [DataField, AutoNetworkedField] public bool Adult;
}

[RegisterComponent, NetworkedComponent]
public sealed partial class SiliconModestyComponent : Component;

public sealed partial class ToggleSiliconModestyEvent : InstantActionEvent;

[Prototype]
public sealed partial class SiliconInteractionPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public HashSet<ProtoId<BorgSubtypePrototype>> Subtypes = [];
}
