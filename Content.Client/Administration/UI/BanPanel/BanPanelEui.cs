using Content.Client.Eui;
using Content.Shared.Administration;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client.Administration.UI.BanPanel;

[UsedImplicitly]
public sealed class BanPanelEui : BaseEui
{
    private BanPanel BanPanel { get; }

    public BanPanelEui()
    {
        BanPanel = new BanPanel();
        BanPanel.OnClose += () => SendMessage(new CloseEuiMessage());
        // Arcane-Edit-Start
        BanPanel.BanSubmitted += ban =>
        {
            SendMessage(new BanPanelEuiStateMsg.CreateBanRequest(ban));
            BanPanel.UpdateSubmissionPending(true);
        };
        // Arcane-Edit-End
        BanPanel.PlayerChanged += player => SendMessage(new BanPanelEuiStateMsg.GetPlayerInfoRequest(player));
        BanPanel.PardonPunishmentRequested += id => SendMessage(new BanPanelEuiStateMsg.PardonPunishmentRequest(id)); // Arcane
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is not BanPanelEuiState s)
        {
            return;
        }

        BanPanel.UpdateBanFlag(s.HasBan);
        BanPanel.UpdatePlayerData(s.PlayerName);
        // Arcane-Start
        BanPanel.UpdateSubmissionPending(s.SubmittingBan);
        BanPanel.UpdateActivePunishments(s.ActivePunishments, s.RestrictionsStatus);
        // Arcane-End
    }

    public override void Opened()
    {
        BanPanel.OpenCentered();
    }

    public override void Closed()
    {
        BanPanel.Close();
        BanPanel.Dispose();
    }
}
