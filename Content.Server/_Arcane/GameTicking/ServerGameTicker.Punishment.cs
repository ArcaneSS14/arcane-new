using Content.Shared.Roles;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking;

public sealed partial class ServerGameTicker
{
    private static readonly ProtoId<JobPrototype> DClassJob = "DClass";

    private bool IsPunishmentJobAllowed(ICommonSession player, string? jobId)
    {
        if (_banManager.IsDClassBanned(player))
            return jobId == DClassJob.Id;

        return jobId == null || !ProtoMan.TryIndex<JobPrototype>(jobId, out var job) || !job.RestrictedDClassOnly;
    }
}
