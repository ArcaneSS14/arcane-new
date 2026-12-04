using Content.Shared.Dataset;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.StationEvents;

[RegisterComponent]
public sealed partial class WackyLawComponent : Component
{
    [DataField] public ProtoId<DatasetPrototype> DepartmentDataset = "WackyLawDepartments";
    [DataField] public ProtoId<DatasetPrototype> LawsDataset = "WackyLaws";
    [DataField] public HashSet<ProtoId<DatasetPrototype>> LiteralDatasets = ["WackyLawDrinks"];
}
