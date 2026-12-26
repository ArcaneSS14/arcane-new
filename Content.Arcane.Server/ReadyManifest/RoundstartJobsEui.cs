using Content.Arcane.Shared.ReadyManifest;
using Content.Server.EUI;
using Content.Shared.Eui;

namespace Content.Arcane.Server.ReadyManifest;

/// <summary>
/// The server endpoint for the privileged pre-round roster.
/// </summary>
public sealed class RoundstartJobsEui(RoundstartJobsSystem system) : BaseEui
{
    public override EuiStateBase GetNewState() => system.BuildState(Player);

    public override void HandleMessage(EuiMessageBase msg)
    {
        if (msg is SetRoundstartJobMessage change)
            system.SetJob(Player, change.User, change.Job);
        else
            base.HandleMessage(msg);
    }

    public override void Closed() => system.OnClosed(Player);
}
