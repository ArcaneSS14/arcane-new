using Content.Arcane.Shared.ReadyManifest;
using Content.Client.Eui;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Arcane.Client.ReadyManifest;

/// <summary>
/// Connects the native roster window to the server's authorized EUI.
/// </summary>
[UsedImplicitly]
public sealed class RoundstartJobsEui : BaseEui
{
    private readonly RoundstartJobsWindow _window = new();

    public RoundstartJobsEui()
    {
        _window.OnClose += () => SendMessage(new CloseEuiMessage());
        _window.ChangeRequested += (player, job) => SendMessage(new SetRoundstartJobMessage(player, job));
    }

    public override void Opened() => _window.OpenCentered();

    public override void Closed() => _window.Close();

    public override void HandleState(EuiStateBase state)
    {
        if (state is RoundstartJobsState roster)
            _window.Update(roster);
    }
}
