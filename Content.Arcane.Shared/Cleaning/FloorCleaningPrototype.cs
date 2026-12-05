using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Cleaning;

[Prototype]
public sealed partial class FloorCleaningPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField] public TimeSpan Interval = TimeSpan.FromMinutes(20);
    [DataField] public TimeSpan Warning = TimeSpan.FromSeconds(10);
    [DataField] public HashSet<ProtoId<TagPrototype>> Tags = [];
    [DataField] public HashSet<ProtoId<TagPrototype>> ExcludedTags = [];
}
