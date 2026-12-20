using Content.Shared.Antag;

namespace Content.Arcane.Server.GameRules.SecretPlus;

/// <summary>Chaos costs for Secret+ rules and individual antagonist slots.</summary>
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
