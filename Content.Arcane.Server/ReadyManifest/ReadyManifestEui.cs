using Content.Arcane.Shared.ReadyManifest;
using Content.Server.EUI;
using Content.Shared.Eui;

namespace Content.Arcane.Server.ReadyManifest;

public sealed class ReadyManifestEui(ReadyManifestSystem system, RoundstartJobsSystem jobs) : BaseEui
{
    public override EuiStateBase GetNewState()
    {
        return new ReadyManifestEuiState(system.CurrentManifest, jobs.PublicCounts(), jobs.OwnJob(Player.UserId), jobs.CanManage(Player));
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        if (msg is OpenRoundstartJobsMessage)
            jobs.TryOpen(Player);
        else
            base.HandleMessage(msg);
    }

    public override void Closed()
    {
        base.Closed();

        system.OnEuiClosed(Player);
    }
}
