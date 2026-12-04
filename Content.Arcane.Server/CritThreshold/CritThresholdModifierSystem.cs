using System.Linq;
using Content.Shared.FixedPoint;
using Content.Arcane.Shared.CritThreshold;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;

namespace Content.Arcane.Server.CritThreshold;

/// <summary>
///     Scales crit and death thresholds by everything that answers <see cref="RefreshCritThresholdEvent"/>.
/// </summary>
public sealed partial class CritThresholdModifierSystem : EntitySystem
{
    [Dependency] private MobThresholdSystem _mobThreshold = default!;

    private static readonly MobState[] ScaledStates = [MobState.SoftCrit, MobState.Critical, MobState.Dead];

    private readonly Dictionary<EntityUid, bool> _pendingRefreshes = new();

    [Dependency] private StatusEffectsSystem _status = default!;

    [SubscribeLocalEvent]
    private void OnRelay(Entity<StatusEffectContainerComponent> ent, ref RefreshCritThresholdEvent args)
        => _status.RelayEvent(ent, ref args);

    [SubscribeLocalEvent]
    private void OnEffectApplied(Entity<CritThresholdModifierStatusEffectComponent> ent, ref StatusEffectAppliedEvent args)
    {
        RefreshCritThreshold(args.Target);
    }

    [SubscribeLocalEvent]
    private void OnEffectRemoved(Entity<CritThresholdModifierStatusEffectComponent> ent, ref StatusEffectRemovedEvent args)
    {
        RefreshCritThreshold(args.Target);
    }

    [SubscribeLocalEvent]
    private void OnRefreshCritThreshold(Entity<CritThresholdModifierStatusEffectComponent> ent, ref StatusEffectRelayedEvent<RefreshCritThresholdEvent> args)
    {
        var evArgs = args.Args;
        evArgs.Raise = MathF.Max(evArgs.Raise, ent.Comp.Modifier);
        evArgs.Drop = MathF.Min(evArgs.Drop, ent.Comp.Modifier);
        args.Args = evArgs;
    }

    public void RefreshCritThreshold(Entity<MobThresholdsComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        // Setting thresholds can change the mob's mood. Apply any new modifier after the current pass.
        if (!_pendingRefreshes.TryAdd(ent.Owner, false))
        {
            _pendingRefreshes[ent.Owner] = true;
            return;
        }

        try
        {
            do
            {
                _pendingRefreshes[ent.Owner] = false;
                ApplyCritThresholdModifier((ent.Owner, ent.Comp));
            } while (_pendingRefreshes[ent.Owner] && TryComp(ent.Owner, out ent.Comp));
        }
        finally
        {
            _pendingRefreshes.Remove(ent.Owner);
        }
    }

    private void ApplyCritThresholdModifier(Entity<MobThresholdsComponent> ent)
    {
        var ev = new RefreshCritThresholdEvent();
        RaiseLocalEvent(ent, ref ev);
        var modifier = ev.Raise * ev.Drop * ev.Modifier;

        // Thresholds are cached only while scaled, so what other systems set in between is kept.
        if (!TryComp<CritThresholdModifiedComponent>(ent, out var modified))
        {
            if (modifier == 1f)
                return;

            modified = AddComp<CritThresholdModifiedComponent>(ent);
            foreach (var state in ScaledStates)
            {
                if (_mobThreshold.TryGetThresholdForState(ent, state, out var threshold, ent.Comp))
                    modified.Baseline[state] = threshold.Value;
            }
        }

        // External setters write effective thresholds, so remove the previous scaling before caching their changes.
        foreach (var state in ScaledStates)
        {
            if (modified.Baseline.TryGetValue(state, out var baseline)
                && _mobThreshold.TryGetThresholdForState(ent, state, out var threshold, ent.Comp)
                && threshold.Value != FixedPoint2.New(baseline.Float() * modified.Modifier))
                modified.Baseline[state] = FixedPoint2.New(threshold.Value.Float() / modified.Modifier);
        }

        // Raising goes from death down and lowering from crit up, so a mob never passes through death on the way.
        var states = ScaledStates.Where(modified.Baseline.ContainsKey).ToList();
        if (states.Count > 0
            && _mobThreshold.TryGetThresholdForState(ent, states[0], out var current, ent.Comp)
            && modified.Baseline[states[0]].Float() * modifier > current.Value.Float())
            states.Reverse();

        foreach (var state in states)
        {
            var next = FixedPoint2.New(modified.Baseline[state].Float() * modifier);
            if (_mobThreshold.TryGetThresholdForState(ent, state, out var threshold, ent.Comp) && threshold.Value == next)
                continue;

            _mobThreshold.SetMobStateThreshold(ent, next, state, ent.Comp);
        }

        modified.Modifier = modifier;

        if (modifier == 1f)
            RemComp<CritThresholdModifiedComponent>(ent);
    }
}
