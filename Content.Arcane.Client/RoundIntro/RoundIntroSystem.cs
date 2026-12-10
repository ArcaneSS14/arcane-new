using Content.Arcane.Shared.RoundIntro;
using Content.Shared.GameTicking;

namespace Content.Arcane.Client.RoundIntro;

/// <summary>
///     Forwards round-intro and lobby events to the local UI.
/// </summary>
public sealed partial class RoundIntroSystem : EntitySystem
{
    internal event Action<RoundIntroEvent>? IntroReceived;
    internal event Action? LobbyJoined;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RoundIntroEvent>(OnRoundIntro);
        SubscribeNetworkEvent<TickerJoinLobbyEvent>(OnLobbyJoined);
    }

    private void OnRoundIntro(RoundIntroEvent ev)
    {
        IntroReceived?.Invoke(ev);
    }

    private void OnLobbyJoined(TickerJoinLobbyEvent ev)
    {
        LobbyJoined?.Invoke();
    }
}
