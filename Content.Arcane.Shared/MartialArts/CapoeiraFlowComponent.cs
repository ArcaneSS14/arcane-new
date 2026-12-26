namespace Content.Arcane.Shared.MartialArts;

/// <summary>
/// Goes on a martial art to make combos flashy: finishing a combo plays a somersault.
/// </summary>
[RegisterComponent, NetworkedComponent, Access(typeof(CapoeiraFlowSystem))]
public sealed partial class CapoeiraFlowComponent : Component;
