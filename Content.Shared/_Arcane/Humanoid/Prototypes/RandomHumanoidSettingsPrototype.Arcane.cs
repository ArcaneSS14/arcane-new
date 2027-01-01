using Content.Shared.Destructible.Thresholds;
using Robust.Shared.Prototypes;

namespace Content.Shared.Humanoid.Prototypes;

public sealed partial class RandomHumanoidSettingsPrototype
{
    /// <summary>
    /// Overrides the inherited blacklist unless a single species is forced.
    /// </summary>
    [DataField]
    public List<ProtoId<SpeciesPrototype>>? AllowedSpecies { get; private set; }

    /// <summary>
    /// Height in centimeters, limited by the selected species' scale range.
    /// </summary>
    [DataField]
    public MinMax? HeightRange { get; private set; }
}
