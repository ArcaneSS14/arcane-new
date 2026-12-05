using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Achievements;

[Prototype]
public sealed partial class AchievementCategoryPrototype : IPrototype
{
    public const string Forgotten = "Forgotten";

    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField]
    public int Priority;
}
