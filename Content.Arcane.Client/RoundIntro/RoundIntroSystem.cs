using Content.Arcane.Shared.RoundIntro;
using Content.Shared.GameTicking;

namespace Content.Arcane.Client.RoundIntro;

/// <summary>
///     Forwards round-intro and lobby status events to the local UI.
/// </summary>
public sealed partial class RoundIntroSystem : EntitySystem
{
    internal event Action<RoundIntroEvent>? IntroReceived;
    internal event Action? LobbyJoined;
    internal event Action<TickerLobbyStatusEvent>? LobbyStatusReceived;
    internal event Action<TickerLobbyCountdownEvent>? LobbyCountdownReceived;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RoundIntroEvent>(OnRoundIntro);
        SubscribeNetworkEvent<TickerJoinLobbyEvent>(OnLobbyJoined);
        SubscribeNetworkEvent<TickerLobbyStatusEvent>(OnLobbyStatus);
        SubscribeNetworkEvent<TickerLobbyCountdownEvent>(OnLobbyCountdown);
    }

    private void OnRoundIntro(RoundIntroEvent ev)
    {
        IntroReceived?.Invoke(ev);
    }

    private void OnLobbyJoined(TickerJoinLobbyEvent ev)
    {
        LobbyJoined?.Invoke();
    }

    private void OnLobbyStatus(TickerLobbyStatusEvent ev)
    {
        LobbyStatusReceived?.Invoke(ev);
    }

    private void OnLobbyCountdown(TickerLobbyCountdownEvent ev)
    {
        LobbyCountdownReceived?.Invoke(ev);
    }
}
