namespace Content.Arcane.Server.Silicons;

[RegisterComponent, Access(typeof(SiliconInteractableSystem))]
public sealed partial class SiliconInteractionGrantsComponent : Component
{
    public readonly Dictionary<Type, IComponent> Added = new();

    /// <summary>Owned component names survive map saving; runtime instance checks still protect replacements.</summary>
    [DataField]
    public HashSet<string> OwnedNames = new();

    [DataField]
    public bool GrantsInitialized;

    /// <summary>The action reference is remapped with the saved entity tree.</summary>
    [DataField]
    public EntityUid? Action;
}
