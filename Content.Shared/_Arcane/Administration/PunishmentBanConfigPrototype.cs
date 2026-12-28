using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._Arcane.Administration;

/// <summary>
/// Configures which jobs are blocked by hard-pacifism restrictions.
/// </summary>
[Prototype]
public sealed partial class PunishmentBanConfigPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Additional jobs blocked regardless of department membership.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<JobPrototype>> HardRestrictedJobs = [];

    /// <summary>
    /// Departments whose current jobs are all blocked.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<DepartmentPrototype>> HardRestrictedDepartments = [];
}
