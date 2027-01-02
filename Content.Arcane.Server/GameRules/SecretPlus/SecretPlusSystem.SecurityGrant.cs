using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;

namespace Content.Arcane.Server.GameRules.SecretPlus;

public sealed partial class SecretPlusSystem
{
    private static readonly TimeSpan SecurityGrantInterval = TimeSpan.FromMinutes(30);
    [Dependency] private SharedCargoSystem _grantAccounts = default!;

    private TimeSpan? _nextSecurityGrant;

    public TimeSpan? SecurityGrantReadyAt(EntityUid station, ProtoId<CargoAccountPrototype> account, int reward)
    {
        return TryGetGrantBudget(station, account, reward) != null
            ? _nextSecurityGrant ?? GameTicker.RoundStartTimeSpan + SecurityGrantInterval
            : null;
    }

    private SecretPlusComponent? TryGetGrantBudget(EntityUid station, ProtoId<CargoAccountPrototype> account, int reward)
    {
        if (GameTicker.RunLevel != GameRunLevel.InRound || reward <= 0 ||
            !TryComp<StationBankAccountComponent>(station, out var bank) ||
            !_grantAccounts.TryGetAccount((station, bank), account, out var balance) || balance > int.MaxValue - reward)
            return null;

        // A release has one owner. Do not select an arbitrary scheduler if an admin started two.
        SecretPlusComponent? budget = null;
        var active = EntityQueryEnumerator<SecretPlusComponent, ActiveGameRuleComponent>();
        while (active.MoveNext(out _, out var candidate, out _))
        {
            if (budget != null)
                return null;
            budget = candidate;
        }
        return budget is { SecurityReserve: > 0 } && float.IsFinite(budget.SecurityReserve) &&
            float.IsFinite(budget.ChaosScore - budget.SecurityReserve) ? budget : null;
    }

    public bool TryReleaseSecurityGrant(EntityUid station, ProtoId<CargoAccountPrototype> account, int reward)
    {
        var budget = TryGetGrantBudget(station, account, reward);
        var now = Timing.CurTime;
        var previousDeadline = _nextSecurityGrant;
        if (budget == null || now < (previousDeadline ?? GameTicker.RoundStartTimeSpan + SecurityGrantInterval))
            return false;

        // The bank broadcasts synchronously. A second console must already see the spent reserve.
        var previousScore = budget.ChaosScore;
        var reserve = budget.SecurityReserve;
        budget.SecurityReserve = 0;
        budget.ChaosScore -= reserve;
        _nextSecurityGrant = now + SecurityGrantInterval;
        if (!_grantAccounts.TryAdjustBankAccount(station, account, reward))
        {
            budget.ChaosScore = previousScore;
            budget.SecurityReserve = reserve;
            _nextSecurityGrant = previousDeadline;
            return false;
        }

        RaiseLocalEvent(new SecurityGrantChangedEvent());
        return true;
    }
}

public sealed class SecurityGrantChangedEvent : EntityEventArgs;
