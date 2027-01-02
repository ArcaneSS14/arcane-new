// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.UserInterface.Controls;
using Content.Trauma.Shared.Antag;
// Arcane-Start
using System.Globalization;
using Content.Client.Localizations;
using Robust.Shared.Timing;
// Arcane-End

namespace Content.Trauma.Client.Antag.UI;

[GenerateTypedNameReferences]
public sealed partial class AntagSummonerWindow : FancyWindow
{
    // Arcane-Start
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DynamicLocalizationManager _localization = default!;
    private SecurityGrantUiState? _state;
    private bool _grantAvailable;
    // Arcane-End

    public event Action? OnSummonPressed;

    public AntagSummonerWindow()
    {
        IoCManager.InjectDependencies(this); // Arcane
        RobustXamlLoader.Load(this);
        SummonButton.Disabled = true; // Arcane

        SummonButton.OnPressed += _ => OnSummonPressed?.Invoke();
    }

    // Arcane-Edit-Start
    public void SetState(SecurityGrantUiState? state)
    {
        _state = state;
        RefreshRewardLabel();
        RefreshAvailability();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += OnCultureChanged;
        RefreshRewardLabel();
    }

    protected override void ExitedTree()
    {
        _localization.CultureChanged -= OnCultureChanged;
        base.ExitedTree();
    }

    private void OnCultureChanged(CultureInfo previous, CultureInfo current) => RefreshRewardLabel();

    private void RefreshRewardLabel()
    {
        RewardLabel.Text = _state is { ReadyAt: not null } state
            ? Loc.GetString("security-grant-reward", ("amount", state.Reward))
            : Loc.GetString("security-grant-unavailable");
    }

    private void RefreshAvailability()
    {
        var available = _state?.ReadyAt is { } ready && _timing.CurTime >= ready;
        if (_grantAvailable == available)
            return;

        _grantAvailable = available;
        SummonButton.Disabled = !available;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        RefreshAvailability();
    }
    // Arcane-Edit-End
}
