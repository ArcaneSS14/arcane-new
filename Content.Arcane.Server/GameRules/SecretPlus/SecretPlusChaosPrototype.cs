using Content.Shared.Antag;

namespace Content.Arcane.Server.GameRules.SecretPlus;

/// <summary>Secret+ costs keyed by rule and, for population-scaled costs, its specific antagonist roles.</summary>
[Prototype]
public sealed partial class SecretPlusChaosPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public Dictionary<EntProtoId, float> RuleScores = new();

    [DataField]
    public Dictionary<EntProtoId, Dictionary<ProtoId<AntagSpecifierPrototype>, float>> AntagScores = new();
}
