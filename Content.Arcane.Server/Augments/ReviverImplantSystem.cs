// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Common.Medical.Defibrillator;
using Content.Arcane.Server.Medical.Respiration;
using Content.Arcane.Shared.Medical.Heart;
using Content.Medical.Common.Body;
using Content.Medical.Shared.Cybernetics;
using Content.Server.EUI;
using Content.Server.Ghost;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Augments;

public sealed partial class ReviverImplantSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private HeartRateSystem _heart = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _mobThreshold = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRottingSystem _rotting = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    // Healing can raise MobStateChangedEvent before the tick's full cost is known.
    private EntityUid? _treatingImplant;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<ReviverImplantComponent, OrganGotRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<ReviverImplantComponent, EmpPulseEvent>(OnEmp, after: [typeof(CyberneticsSystem)]);
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            return;

        foreach (var reviver in _body.GetOrgans<ReviverImplantComponent>(args.Target))
        {
            if (reviver.Comp.ReviveAt != null && reviver.Owner != _treatingImplant && !IsOxygenKnockout(args.Target))
                FinishTreatment(reviver.Comp, args.Target);
        }
    }

    private bool IsOxygenKnockout(EntityUid body)
        => _status.TryGetStatusEffect(body, OxygenKnockoutSystem.OxygenSleep, out _);

    private void FinishTreatment(ReviverImplantComponent reviver, EntityUid body)
    {
        StartCooldown(reviver, _timing.CurTime);
        _popup.PopupEntity(Loc.GetString("reviver-implant-recharging", ("seconds", (int) reviver.Cost.TotalSeconds)),
            body,
            body);
    }

    private static void StartCooldown(ReviverImplantComponent reviver, TimeSpan now)
    {
        reviver.ReviveAt = null;
        reviver.CooldownUntil = now + reviver.Cost;
    }

    private void OnRemoved(Entity<ReviverImplantComponent> ent, ref OrganGotRemovedEvent args)
    {
        if (ent.Comp.ReviveAt == null)
            return;

        // A transplant must not transfer a pending revival or bypass a recharge.
        StartCooldown(ent.Comp, _timing.CurTime);
    }

    private void OnEmp(Entity<ReviverImplantComponent> ent, ref EmpPulseEvent args)
    {
        if (ent.Comp.ReviveAt != null)
            ent.Comp.Cost += ent.Comp.EmpPenalty;
        else
        {
            var now = _timing.CurTime;
            var cooldownStart = ent.Comp.CooldownUntil > now ? ent.Comp.CooldownUntil : now;
            ent.Comp.CooldownUntil = cooldownStart + ent.Comp.EmpPenalty;
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ReviverImplantComponent, EnabledOrganComponent, OrganComponent>();
        while (query.MoveNext(out var uid, out var reviver, out _, out var organ))
        {
            if (now < reviver.NextHeal
                || organ.Body is not {} body || !TryComp<MobStateComponent>(body, out var mobState))
                continue;

            reviver.NextHeal = now + reviver.HealInterval;
            var down = _mobState.IsIncapacitated(body, mobState) || IsOxygenKnockout(body);
            if (!down && reviver.ReviveAt == null)
                continue;

            var eligible = !_rotting.IsRotten(body)
                && !HasComp<DebrainedComponent>(body)
                && (mobState.CurrentState != MobState.Dead || CanTreatDead(body));

            if (reviver.ReviveAt is not {} reviveAt)
            {
                if (!eligible || now < reviver.CooldownUntil)
                    continue;

                reviver.Cost = TimeSpan.Zero;
                reviver.ReviveAt = now + reviver.ReviveDelay;
                _popup.PopupEntity(Loc.GetString("reviver-implant-started"), body, body);
                continue;
            }

            if (!eligible)
            {
                FinishTreatment(reviver, body);
                continue;
            }

            _treatingImplant = uid;
            try
            {
                if (mobState.CurrentState == MobState.Dead && now >= reviveAt)
                    TryRevive((uid, reviver), (body, mobState));

                Heal(reviver, body);
            }
            finally
            {
                _treatingImplant = null;
            }

            // TG's delayed heal can still land after waking. Keep one dose at the implant's own
            // cadence so the first breath doesn't immediately put the patient back in crit.
            if (mobState.CurrentState == MobState.Alive && !IsOxygenKnockout(body) &&
                (!down || _mobThreshold.CheckVitalDamage(body) <= 0))
                FinishTreatment(reviver, body);
        }
    }

    private bool CanTreatDead(EntityUid body)
    {
        if (HasComp<UnrevivableComponent>(body))
            return false;

        // A stopped heart can restart. A missing or disabled heart cannot.
        return !_heart.RequiresHeart(body)
            || _heart.GetHeart(body) is { } installed && HasComp<EnabledOrganComponent>(installed.Owner);
    }

    private void Heal(ReviverImplantComponent reviver, EntityUid body)
    {
        // HealEvenly(body) would apply the full amount separately to every limb.
        var parts = _body.GetVitalParts(body);
        foreach (var (group, amount) in reviver.Heal)
        {
            var remaining = amount;
            foreach (var part in parts)
            {
                if (remaining <= 0)
                    break;

                if (!TryComp<DamageableComponent>(part, out var damageable) ||
                    !_damageable.GetDamagePerGroup((part, damageable)).TryGetValue(group, out var damage) || damage <= 0)
                    continue;

                var healed = _damageable.HealEvenly((part, damageable), -remaining, group);
                remaining += healed.GetTotal();
            }

            if (remaining < amount && reviver.HealCost.TryGetValue(group, out var cost))
                reviver.Cost += cost;
        }
    }

    private void TryRevive(Entity<ReviverImplantComponent> ent, Entity<MobStateComponent> body)
    {
        if (!_mobThreshold.TryGetThresholdForState(body, MobState.Dead, out var threshold) ||
            _mobThreshold.CheckVitalDamage(body.Owner) >= threshold)
            return;

        // Respect Arcane's brain-death veto without simulating an external shock or consuming medicine.
        var treatment = new DefibrillatorTreatmentEvent(ent.Owner, body.Owner, false);
        RaiseLocalEvent(body.Owner, ref treatment);
        if (!treatment.CanRevive)
            return;

        if (_heart.RequiresHeart(body))
        {
            if (_heart.GetHeart(body) is not { } installed || !HasComp<EnabledOrganComponent>(installed.Owner))
                return;

            if (installed.Comp is { } heart && _heart.GetState(heart) == HeartState.Stopped)
                _heart.SetRate(installed.Owner, heart, heart.NormalRate, true);
        }

        _mobState.ChangeMobState(body, MobState.Critical, body.Comp, ent);
        // Healing may already be complete, leaving no further damage change to clear critical.
        _mobThreshold.VerifyThresholds(body, mobState: body.Comp);
        if (_mobState.IsDead(body, body.Comp))
            return;

        ent.Comp.Cost += ent.Comp.ReviveCost;
        ent.Comp.ReviveAt = _timing.CurTime + ent.Comp.ReviveRetryDelay;

        _audio.PlayPvs(ent.Comp.ReviveSound, body);
        _popup.PopupEntity(Loc.GetString("reviver-implant-revived", ("target", body.Owner)),
            body,
            PopupType.MediumCaution);

        if (_mind.TryGetMind(body, out _, out var mind)
            && mind.CurrentEntity != body.Owner
            && _player.TryGetSessionById(mind.UserId, out var session))
            _eui.OpenEui(new ReturnToBodyEui(mind, _mind, _player), session);
    }
}
