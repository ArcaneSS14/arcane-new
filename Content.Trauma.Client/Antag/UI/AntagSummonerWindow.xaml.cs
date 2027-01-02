// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.UserInterface.Controls;
using Content.Trauma.Shared.Antag;
using Robust.Shared.Timing; // Arcane

namespace Content.Trauma.Client.Antag.UI;

[GenerateTypedNameReferences]
public sealed partial class AntagSummonerWindow : FancyWindow
{
    // Arcane-Start
    [Dependency] private IGameTiming _timing = default!;
    private TimeSpan? _readyAt;
    // Arcane-End

    public event Action? OnSummonPressed;

    public AntagSummonerWindow()
    {
        IoCManager.InjectDependencies(this); // Arcane
        RobustXamlLoader.Load(this);

        SummonButton.OnPressed += _ => OnSummonPressed?.Invoke();
    }

    // Arcane-Edit-Start
    public void SetState(SecurityGrantUiState? state)
    {
        _readyAt = state?.ReadyAt;
        RewardLabel.Text = _readyAt == null
            ? Loc.GetString("security-grant-unavailable")
            : Loc.GetString("security-grant-reward", ("amount", state!.Reward));
        SummonButton.Disabled = _readyAt == null || _timing.CurTime < _readyAt.Value;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_readyAt is { } ready && SummonButton.Disabled && _timing.CurTime >= ready)
            SummonButton.Disabled = false;
    }
    // Arcane-Edit-End
}
