using Content.Shared.Preferences;

namespace Content.Server.Database;

/// <summary>
/// Detached persisted values, the sanitized editor projection, and the canonical
/// loader projection used to reconcile legacy appearance aliases.
/// </summary>
public sealed record ProfileEditBaseline(Profile Stored, Profile Presented, Profile CanonicalStored, string? Version = null);

public sealed record ProfileEditingData(Preference Preferences, IReadOnlyDictionary<int, string> Versions);

public enum ProfileSaveOutcome : byte
{
    Conflict,
    Unchanged,
    Saved,
}
