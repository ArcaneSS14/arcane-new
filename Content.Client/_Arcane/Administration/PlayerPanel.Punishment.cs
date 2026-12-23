namespace Content.Client.Administration.UI.PlayerPanel;

public sealed partial class PlayerPanel
{
    public void SetActivePunishments(int? count)
    {
        ActivePunishments.Text = count is { } value
            ? Loc.GetString("player-panel-active-punishments", ("count", value))
            : null;
    }
}
