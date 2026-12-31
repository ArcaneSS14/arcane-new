using Content.Shared.Access.Systems;
using Content.Shared.PDA;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Access.Components;

[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState(true)]
[Access(typeof(SharedIdCardSystem), typeof(SharedPdaSystem), typeof(SharedAgentIdCardSystem), Other = AccessPermissions.ReadWrite)]
public sealed partial class IdCardComponent : Component
{
    [DataField]
    [AutoNetworkedField]
    // FIXME Friends
    public string? FullName;

    [DataField]
    [AutoNetworkedField]
    [Access(typeof(SharedIdCardSystem), typeof(SharedPdaSystem), typeof(SharedAgentIdCardSystem), Other = AccessPermissions.ReadWrite)]
    public LocId? JobTitle;

    [DataField]
    [AutoNetworkedField]
    private string? _jobTitle;

    [Access(typeof(SharedIdCardSystem), typeof(SharedPdaSystem), typeof(SharedAgentIdCardSystem), Other = AccessPermissions.ReadWriteExecute)]
    public string? LocalizedJobTitle { set => _jobTitle = value; get => _jobTitle ?? (JobTitle != null ? Loc.GetString(JobTitle) : string.Empty); }

    // Arcane-Start
    /// <summary>
    /// Official alternate title selected for the card, or null for a custom or default job title.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<JobAlternateTitlePrototype>? AlternateTitle;

    /// <summary>
    /// Job for which the alternate title was selected. A linked crew record may later refer to a different job.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<JobPrototype>? AlternateTitleJob;
    // Arcane-End

    /// <summary>
    /// The state of the job icon rsi.
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public ProtoId<JobIconPrototype> JobIcon = "JobIconUnknown";

    // Arcane-Start
    /// <summary>
    /// Whether this card's job icon may replace the ordinary typing indicator.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool ShowDepartmentTypingIndicator = true;
    // Arcane-End

    /// <summary>
    /// Holds the job prototype when the ID card has no associated station record
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public ProtoId<JobPrototype>? JobPrototype;

    /// <summary>
    /// The proto IDs of the departments associated with the job
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public List<ProtoId<DepartmentPrototype>> JobDepartments = new();

    /// <summary>
    /// Determines if accesses from this card should be logged by <see cref="AccessReaderComponent"/>
    /// </summary>
    [DataField]
    [AutoNetworkedField] // Goobstation
    [Access( Other = AccessPermissions.ReadWrite)] // Goobstation
    public bool BypassLogging;

    [DataField]
    public LocId NameLocId = "access-id-card-component-owner-name-job-title-text";

    [DataField]
    public LocId FullNameLocId = "access-id-card-component-owner-full-name-job-title-text";

    [DataField]
    [Access( Other = AccessPermissions.ReadWrite)] // Goobstation
    public bool CanMicrowave = true;
}
