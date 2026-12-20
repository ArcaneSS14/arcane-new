using System.Linq;
using Content.Arcane.Common.CCVar;
using Content.Goobstation.Server.StationEvents.Components;
using Content.Goobstation.Shared.StationEvents;
using Content.Server.Administration.Logs;
using Content.Server.StationEvents;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.Antag.Selectors;
using Content.Shared.Database;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Ghost.Components;
using Content.Shared.Humanoid;
using Content.Shared.Random.Helpers;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Random;

namespace Content.Arcane.Server.GameRules.SecretPlus;

/// <summary>Spends the round's chaos budget on compatible antagonists and station events.</summary>
public sealed partial class SecretPlusSystem : GameRuleSystem<SecretPlusComponent>
{
    private static readonly ProtoId<SecretPlusChaosPrototype> ChaosProfile = "ArcaneSecretPlusChaos";
    private static readonly EntProtoId LoneZombieRule = "Zombie";

    [Dependency] private AntagSelectionSystem _antags = default!;
    [Dependency] private EntityTableSystem _entityTables = default!;
    [Dependency] private EventManagerSystem _events = default!;
    [Dependency] private IAdminLogManager _adminLogs = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
    }

    protected override void Added(Entity<SecretPlusComponent, GameRuleComponent> ent, ref GameRuleAddedEvent args)
    {
        base.Added(ent, ref args);
        var scheduler = ent.Comp1;
        var players = ConnectedPlayerCount();
        scheduler.ChaosScore = -RobustRandom.NextFloat(scheduler.MinStartingChaos * players, scheduler.MaxStartingChaos * players) *
            _cfg.GetCVar(ArcaneCVars.SecretPlusRoundstartChaosMultiplier);

        var variation = MathF.Pow(RobustRandom.NextFloat(), scheduler.ChaosChangeVariationExponent);
        scheduler.ChaosChangeVariation = MathHelper.Lerp(1f, RobustRandom.Prob(0.5f)
            ? scheduler.ChaosChangeVariationMin
            : scheduler.ChaosChangeVariationMax, variation);

        if (!scheduler.NoRoundstartAntags && scheduler.ChaosScore < 0 && ProtoMan.Resolve(ChaosProfile, out var profile))
            SelectRoundstartAntags(scheduler, profile, players);
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (ev.JobId is not ("SecurityOfficer" or "SecurityCadet" or "HeadOfSecurity" or "Detective"))
            return;

        foreach (var rule in GameTicker.GetAddedGameRules<SecretPlusComponent>())
        {
            var scheduler = rule.Comp;
            if (ev.LateJoin != scheduler.SecurityBudgetApplied || !scheduler.CreditedSecurityOfficers.Add(ev.Player.UserId))
                continue;

            if (ev.LateJoin)
                scheduler.ChaosScore -= scheduler.ChaosPerSecurityOfficer;
        }
    }

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New != GameRunLevel.InRound)
            return;

        foreach (var rule in GameTicker.GetAddedGameRules<SecretPlusComponent>())
        {
            var scheduler = rule.Comp;
            if (scheduler.SecurityBudgetApplied)
                continue;

            scheduler.ChaosScore = -scheduler.CreditedSecurityOfficers.Count * scheduler.ChaosPerSecurityOfficer;
            scheduler.SecurityBudgetApplied = true;
        }
    }

    protected override void ActiveTick(EntityUid uid, SecretPlusComponent scheduler, GameRuleComponent rule, float frameTime)
    {
        if (GameTicker.RunLevel != GameRunLevel.InRound || !float.IsFinite(_events.EventSpeedup) || _events.EventSpeedup <= 0f)
            return;

        var (living, ghosts) = CountActivePlayers();
        var elapsed = GameTicker.RoundDuration();
        var speed = _events.EventSpeedup;
        var ramp = 1f + (float) elapsed.TotalSeconds * scheduler.SpeedRamping * speed;

        scheduler.ChaosScore += (living * scheduler.LivingChaosChange * ramp + ghosts * scheduler.DeadChaosChange) *
            frameTime * speed * scheduler.ChaosChangeVariation;

        if (!_events.EventsEnabled || Timing.CurTime < scheduler.TimeNextEvent)
            return;

        if (scheduler.TimeNextEvent == TimeSpan.Zero)
        {
            var delay = Math.Max(0f, _cfg.GetCVar(ArcaneCVars.SecretPlusFirstEventDelay));
            scheduler.TimeNextEvent = Timing.CurTime + TimeSpan.FromSeconds(delay / speed);
            return;
        }

        var interval = RobustRandom.NextDouble(scheduler.EventIntervalMin.TotalSeconds, scheduler.EventIntervalMax.TotalSeconds);
        scheduler.TimeNextEvent = Timing.CurTime + TimeSpan.FromSeconds(interval / ramp / speed);

        if (!ProtoMan.Resolve(ChaosProfile, out var profile))
            return;

        var selection = TryComp<SelectedGameRulesComponent>(uid, out var selectedRules)
            ? _entityTables.GetSpawns(selectedRules.ScheduledGameRules).ToHashSet()
            : null;
        var available = scheduler.IgnoreTimings
            ? _events.AllEvents()
            : _events.AvailableEvents(selection == null ? living : null, elapsed, 1f / ramp);
        var weights = new Dictionary<EntProtoId, float>();
        var players = ConnectedPlayerCount();

        foreach (var (proto, stationEvent) in available)
        {
            EntProtoId id = proto.ID;
            if (GameTicker.IsIgnored(id) || selection != null && !selection.Contains(id))
                continue;

            var chaos = RuleChaosScore(profile, proto, players);
            if (chaos is not { } cost)
                continue;

            var weight = EventWeight(scheduler, cost, stationEvent.Weight);
            if (weight > 0f && float.IsFinite(weight))
                weights.Add(id, weight);
        }

        if (weights.Count == 0)
            return;

        var chosen = RobustRandom.Pick(weights);
        if (!ProtoMan.Resolve(chosen, out var chosenProto) ||
            RuleChaosScore(profile, chosenProto, players) is not { } spent ||
            GameTicker.AddGameRule(chosen) is not { } added)
            return;

        added.Comp.CancelPresetOnTooFewPlayers = false;
        scheduler.ChaosScore += spent;
        _adminLogs.Add(LogType.SecretPlusObsolete, $"Secret+ midround rule: {chosen}, cost {spent}, balance {scheduler.ChaosScore}.");
    }

    private void SelectRoundstartAntags(SecretPlusComponent scheduler, SecretPlusChaosPrototype profile, int players)
    {
        var primary = ProtoMan.Index(scheduler.PrimaryAntagsWeightTable).Weights;
        var additional = ProtoMan.Index(scheduler.RoundStartAntagsWeightTable).Weights.ToDictionary();
        var originalChaos = scheduler.ChaosScore;

        for (var attempt = 0; attempt < 50 && scheduler.ChaosScore < 0; attempt++)
        {
            var pool = attempt == 0 ? primary : additional;
            if (pool.Count == 0)
                continue;

            EntProtoId id = RobustRandom.Pick(pool);
            if (GameTicker.IsIgnored(id) ||
                !ProtoMan.Resolve(id, out var proto) ||
                !proto.TryComp<GameRuleComponent>(out var ruleComp, EntityManager.ComponentFactory) ||
                ruleComp.MinPlayers > players)
                continue;

            var cost = RuleChaosScore(profile, proto, players);
            if (cost is not > 0f)
                continue;

            var odds = -scheduler.ChaosScore / cost.Value;
            if (attempt == 0)
                odds *= scheduler.PrimaryAntagChaosBias;

            if (!RobustRandom.Prob(Math.Clamp(odds, 0f, 1f)))
                continue;

            var effectivePlayers = (int) MathF.Round(players * scheduler.ChaosScore / originalChaos);
            var fixedSlots = BuildAntagSlots(proto, effectivePlayers);
            var spent = RuleChaosScore(profile, proto, effectivePlayers, fixedSlots);
            if (spent is not > 0f || GameTicker.AddGameRule(id) is not { } added)
                continue;

            added.Comp.CancelPresetOnTooFewPlayers = false;
            if (fixedSlots != null && TryComp<AntagSelectionComponent>(added, out var selection))
                selection.Antags = fixedSlots;

            if (GameTicker.RunLevel == GameRunLevel.InRound)
                GameTicker.StartGameRule(added.AsNullable());

            scheduler.ChaosScore += spent.Value;
            _adminLogs.Add(LogType.SecretPlusObsolete, $"Secret+ roundstart rule: {id}, cost {spent}, balance {scheduler.ChaosScore}.");

            if (scheduler.IgnoreIncompatible)
                continue;

            if (id == LoneZombieRule)
                return;

            additional.Remove(id.Id);
            if (ProtoMan.TryIndex(id.Id, out IncompatibleGameModesPrototype? incompatible))
            {
                foreach (var other in incompatible.Modes)
                    additional.Remove(other);
            }

            if (additional.Count == 0)
                return;
        }
    }

    private FixedAntagCount[]? BuildAntagSlots(EntityPrototype prototype, int players)
    {
        if (!prototype.TryComp<AntagSelectionComponent>(out var selection, EntityManager.ComponentFactory))
            return null;

        var running = 0;
        var slots = new List<FixedAntagCount>(selection.Antags.Length);
        foreach (var selector in selection.Antags)
        {
            var count = _antags.GetTargetAntagCount(selector, players, ref running);
            if (count > 0)
                slots.Add(new FixedAntagCount { Proto = selector.Proto, PlayerRatio = selector.PlayerRatio, Count = count });
        }

        return slots.ToArray();
    }

    private float? RuleChaosScore(SecretPlusChaosPrototype profile, EntityPrototype prototype, int players, FixedAntagCount[]? slots = null)
    {
        EntProtoId id = prototype.ID;
        if (profile.AntagScores.TryGetValue(id, out var roleScores) && (slots ?? BuildAntagSlots(prototype, players)) is { } counts)
        {
            var score = 0f;
            foreach (var slot in counts)
            {
                if (roleScores.TryGetValue(slot.Proto, out var perAntag))
                    score += perAntag * slot.Count;
            }

            return score;
        }

        return profile.RuleScores.TryGetValue(id, out var cost) ? cost : null;
    }

    private int ConnectedPlayerCount()
    {
        return Math.Max(0, _players.Sessions.Count(session => !_antags.IsDisconnected(session)) + _events.PlayerCountBias);
    }

    private (int Living, int Ghosts) CountActivePlayers()
    {
        var living = 0;
        var ghosts = 0;

        foreach (var player in _players.Sessions)
        {
            if (player.AttachedEntity is not { } entity)
                continue;

            if (HasComp<HumanoidProfileComponent>(entity))
                living++;
            else if (TryComp<GhostComponent>(entity, out var ghost) && ghost.CanReturnToBody)
                ghosts++;
        }

        return (Math.Max(0, living + _events.PlayerCountBias), ghosts);
    }

    private static float EventWeight(SecretPlusComponent scheduler, float cost, float weight)
    {
        var score = MathF.CopySign(MathF.Pow(MathF.Abs(cost), scheduler.ChaosExponent), cost) + scheduler.ChaosOffset;
        score += score < 0f ? -scheduler.ChaosThreshold : scheduler.ChaosThreshold;

        // Preserve the near-zero weighting without dividing by zero on a quiet round.
        var budget = -scheduler.ChaosScore;
        if (MathF.Abs(budget) < 0.001f)
            budget = MathF.CopySign(0.001f, budget);

        var ratio = score / budget;
        if (ratio < 0f)
            ratio = MathF.Abs(score * budget / (scheduler.ChaosThreshold * scheduler.ChaosThreshold));

        var delta = MathF.Abs(MathF.Log(ratio, scheduler.ChaosMatching));
        return weight / (delta + 1f);
    }
}
