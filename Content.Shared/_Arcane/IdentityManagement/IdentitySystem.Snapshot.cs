using Content.Shared.IdentityManagement.Components;
using Robust.Shared.Enums;
using Robust.Shared.Serialization;

namespace Content.Shared.IdentityManagement;

/// <summary>
/// A display-only identity snapshot. Hidden identities contain description keys, never the true name.
/// </summary>
[Serializable, NetSerializable]
public sealed record IdentityNameSnapshot(string? Name, string? AgeKey = null, Gender Gender = Gender.Epicene,
    string? JobTitleKey = null, string? CustomJobTitle = null)
{
    public string Localize()
    {
        if (Name != null)
            return Name;

        var age = Loc.GetString(AgeKey ?? "identity-age-young");
        var gender = Loc.GetString(Gender switch
        {
            Gender.Female => "identity-gender-feminine",
            Gender.Male => "identity-gender-masculine",
            _ => "identity-gender-person"
        });
        var job = CustomJobTitle ?? (JobTitleKey != null ? Loc.GetString(JobTitleKey) : null);
        return job == null ? $"{age} {gender}" : $"{age} {job.ToLowerInvariant()} {gender}";
    }
}

public sealed partial class IdentitySystem
{
    public IdentityNameSnapshot GetEntityIdentitySnapshot(EntityUid uid)
    {
        var representation = GetIdentityRepresentation(uid);
        var attempt = new SeeIdentityAttemptEvent();
        RaiseLocalEvent(uid, attempt);
        if (!attempt.Cancelled)
            return new IdentityNameSnapshot(attempt.NameOverride ?? representation.TrueName);

        return representation.PresumedName != null
            ? new IdentityNameSnapshot(representation.PresumedName)
            : representation.Description ?? new IdentityNameSnapshot(null);
    }
}
