// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Weapons.DelayedKnockdown;
using Content.Goobstation.Shared.Clothing;
using Content.Shared.Armor;
using Content.Shared.Damage.Events;
using Content.Shared.Inventory;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Timing.Components;
using Content.Shared.Timing.Systems;
using Robust.Shared.Timing;

namespace Content.Goobstation.Shared.Weapons.DelayedKnockdown;

public sealed partial class DelayedKnockdownOnHitSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private UseDelaySystem _delay = default!;
    [Dependency] private EntityQuery<StandingStateComponent> _standingQuery = default!;

    [SubscribeLocalEvent]
    private void OnExamine(Entity<ModifyDelayedKnockdownComponent> ent, ref ArmorExamineEvent args)
    {
        var comp = ent.Comp;

        if (comp.Cancel)
        {
            args.Msg.PushNewline();
            args.Msg.AddMarkupOrThrow(Loc.GetString("armor-examine-cancel-delayed-knockdown"));
            return;
        }

        if (comp.DelayDelta != TimeSpan.Zero)
        {
            args.Msg.PushNewline();
            args.Msg.AddMarkupOrThrow(Loc.GetString("armor-examine-modify-delayed-knockdown-delay",
                ("amount", Math.Abs(comp.DelayDelta.TotalSeconds)),
                ("deltasign", Math.Sign(comp.DelayDelta.TotalSeconds))));
        }

        if (comp.KnockdownTimeDelta != TimeSpan.Zero)
        {
            args.Msg.PushNewline();
            args.Msg.AddMarkupOrThrow(Loc.GetString("armor-examine-modify-delayed-knockdown-time",
                ("amount", Math.Abs(comp.KnockdownTimeDelta.TotalSeconds)),
                ("deltasign", Math.Sign(comp.KnockdownTimeDelta.TotalSeconds))));
        }
    }

    [SubscribeLocalEvent]
    private void OnInventoryAttempt(Entity<ModifyDelayedKnockdownComponent> ent, ref InventoryRelayedEvent<DelayedKnockdownAttemptEvent> args)
    {
        OnAttempt(ent, ref args.Args);
    }

    [SubscribeLocalEvent]
    private void OnAttempt(Entity<ModifyDelayedKnockdownComponent> ent, ref DelayedKnockdownAttemptEvent args)
    {
        var comp = ent.Comp;
        if (comp.Cancel)
        {
            args.Cancelled = true;
            return;
        }

        // Arcane-Edit-Start: Reject invalid accumulated durations instead of overflowing TimeSpan.
        if (!TryOffsetTime(args.DelayDelta, comp.DelayDelta, 1, out args.DelayDelta) ||
            !TryOffsetTime(args.KnockdownTimeDelta, comp.KnockdownTimeDelta, 1, out args.KnockdownTimeDelta))
            args.Cancelled = true;
        // Arcane-Edit-End
    }

    // Arcane-Start
    /// <summary>
    /// Resolves delay and knockdown duration through the native protection event
    /// without scheduling or modifying a pending knockdown. Applies a fraction
    /// of the delay modifier, between zero and one.
    /// </summary>
    public bool TryGetKnockdownTimings(EntityUid target, TimeSpan baseDelay, TimeSpan baseKnockdownTime,
        float delayDeltaScale, out TimeSpan delay, out TimeSpan knockdownTime)
    {
        delay = default;
        knockdownTime = default;
        if (TerminatingOrDeleted(target) || !_standingQuery.HasComp(target) ||
            !float.IsFinite(delayDeltaScale) || delayDeltaScale < 0 || delayDeltaScale > 1)
            return false;

        var ev = new DelayedKnockdownAttemptEvent();
        RaiseLocalEvent(target, ref ev);
        if (ev.Cancelled ||
            !TryOffsetTime(baseDelay, ev.DelayDelta, (decimal)delayDeltaScale, out delay) ||
            !TryOffsetTime(baseKnockdownTime, ev.KnockdownTimeDelta, 1, out knockdownTime))
            return false;

        delay = MathHelper.Max(TimeSpan.Zero, delay);
        knockdownTime = MathHelper.Max(TimeSpan.Zero, knockdownTime);

        var limit = (decimal)TimeSpan.MaxValue.Ticks - _timing.CurTime.Ticks;
        return delay.Ticks <= limit && knockdownTime.Ticks <= limit;
    }

    private static bool TryOffsetTime(TimeSpan time, TimeSpan delta, decimal scale, out TimeSpan result)
    {
        // Unbounded values are not playable durations, even if a modifier would make the sum finite.
        if (time == TimeSpan.MaxValue || delta == TimeSpan.MaxValue ||
            time == TimeSpan.MinValue || delta == TimeSpan.MinValue)
        {
            result = default;
            return false;
        }

        // Decimal arithmetic keeps TimeSpan's full tick range precise, even when scaling large deltas.
        var ticks = time.Ticks + decimal.Round(delta.Ticks * scale);
        if (ticks < TimeSpan.MinValue.Ticks || ticks >= TimeSpan.MaxValue.Ticks)
        {
            result = default;
            return false;
        }

        result = TimeSpan.FromTicks((long)ticks);
        return true;
    }
    // Arcane-End

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<DelayedKnockdownComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextKnockdown)
                continue;

            _stun.TryKnockdown(uid, comp.KnockdownTime, comp.Refresh); // Arcane-Edit: stunOnFail: false > default true

            RemCompDeferred(uid, comp);
        }
    }

    [SubscribeLocalEvent]
    private void OnHit(Entity<DelayedKnockdownOnHitComponent> ent, ref StaminaMeleeHitEvent args)
    {
        if (args.HitList.Count == 0)
            return;

        var (uid, comp) = ent;

        // Arcane-Edit-Start: apply on light attacks and optional wide swings, never on thrown collisions
        if (!args.LightAttack && (!comp.ApplyOnHeavyAttack || !args.WideSwing))
            return;
        // Arcane-Edit-End

        if (TryComp(uid, out UseDelayComponent? delay))
            _delay.TryResetDelay((uid, delay), id: comp.UseDelay);

        foreach (var (hit, _) in args.HitList)
        {
            // Arcane-Edit-Start: Reuse the native protection calculation at full strength for direct hits.
            if (!TryGetKnockdownTimings(hit, comp.Delay, comp.KnockdownTime, 1, out var hitDelay, out var hitTime))
                continue;
            // Arcane-Edit-End

            var delayed = EnsureComp<DelayedKnockdownComponent>(hit);
            if (delayed.Started == TimeSpan.Zero)
                delayed.Started = _timing.CurTime;
            // only extend delays and time if it's already there so it can't infinitely stack
            delayed.Delay = MathHelper.Min(hitDelay, delayed.Delay); // Arcane-Edit: use resolved delay
            delayed.NextKnockdown = delayed.Started + delayed.Delay;
            delayed.KnockdownTime = MathHelper.Max(hitTime, delayed.KnockdownTime); // Arcane-Edit: use resolved duration
            delayed.Refresh &= comp.Refresh;
            Dirty(hit, delayed);
        }
    }
}
