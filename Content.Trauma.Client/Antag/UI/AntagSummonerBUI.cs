// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.Antag;

namespace Content.Trauma.Client.Antag.UI;

public sealed partial class AntagSummonerBUI : BoundUserInterface
{
    private AntagSummonerWindow _window;

    public AntagSummonerBUI(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _window = this.CreateWindow<AntagSummonerWindow>();
        _window.SetState(null); // Arcane-Edit: Wait for the authoritative grant state
        _window.OnSummonPressed += () =>
        {
            SendMessage(new SummonAntagMessage()); // Arcane-Edit: Predicted > server only
            Close();
        };
    }

    protected override void Open()
    {
        base.Open();

        _window.SetState(State as SecurityGrantUiState); // Arcane
        _window.OpenCentered();
    }

    // Arcane-Start
    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        _window.SetState(state as SecurityGrantUiState);
    }
    // Arcane-End
}
