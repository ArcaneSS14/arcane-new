// SPDX-License-Identifier: AGPL-3.0-or-later

// Arcane-Edit-Start: Native scheduler and account changes replace immediate antag spawning.
using Content.Arcane.Server.GameRules.SecretPlus;
using Content.Shared.Cargo.Components;
// Arcane-Edit-End
using Content.Trauma.Common.CCVar;
using Content.Trauma.Shared.Antag;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Trauma.Server.Antag;

public sealed partial class AntagSummonerSystem : SharedAntagSummonerSystem
{
    // Arcane-Edit-Start
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private SecretPlusSystem _budget = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    private int _minPlayers;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, TraumaCVars.AntagSummonerMinPlayers, value =>
        {
            _minPlayers = value;
            RefreshOpenGrants();
        }, true);
        SubscribeLocalEvent<AntagSummonerComponent, BoundUIOpenedEvent>(OnOpen);
        SubscribeLocalEvent<SecurityGrantChangedEvent>(_ => RefreshOpenGrants());
        SubscribeLocalEvent<BankBalanceUpdatedEvent>(OnBalanceUpdated);
        _players.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
        base.Shutdown();
    }

    private void OnOpen(Entity<AntagSummonerComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey.Equals(AntagSummonerUiKey.Key))
            UpdateGrantUi(ent);
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        RefreshOpenGrants();
    }

    private void OnBalanceUpdated(ref BankBalanceUpdatedEvent args)
    {
        RefreshOpenGrants();
    }

    private void RefreshOpenGrants()
    {
        var consoles = EntityQueryEnumerator<AntagSummonerComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            if (_ui.IsUiOpen(uid, AntagSummonerUiKey.Key))
                UpdateGrantUi((uid, console));
        }
    }

    private void UpdateGrantUi(Entity<AntagSummonerComponent> ent)
    {
        var readyAt = _players.PlayerCount >= _minPlayers && Station.GetOwningStation(ent.Owner) is { } station
            ? _budget.SecurityGrantReadyAt(station, ent.Comp.Account, ent.Comp.Reward)
            : null;
        if (_ui.TryGetUiState<SecurityGrantUiState>(ent.Owner, AntagSummonerUiKey.Key, out var current) &&
            current.ReadyAt == readyAt && current.Reward == ent.Comp.Reward)
            return;

        _ui.SetUiState(ent.Owner, AntagSummonerUiKey.Key, new SecurityGrantUiState(readyAt, ent.Comp.Reward));
    }

    protected override bool TryClaimGrant(Entity<AntagSummonerComponent> ent, EntityUid station)
    {
        return _players.PlayerCount >= _minPlayers &&
            _budget.TryReleaseSecurityGrant(station, ent.Comp.Account, ent.Comp.Reward);
    }
    // Arcane-Edit-End
}
