using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._Arcane.Administration;

[Prototype]
public sealed partial class PunishmentBanConfigPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public HashSet<ProtoId<JobPrototype>> HardRestrictedJobs = [];

    [DataField]
    public HashSet<ProtoId<DepartmentPrototype>> HardRestrictedDepartments = [];
}
