// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Arcane.Common.Medical.Defibrillator;
using Content.Arcane.Common.Medical.HealthAnalyzer;
using Content.Medical.Shared.Traumas;
using Content.Medical.Common.Body;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;

namespace Content.Arcane.Shared.Surgery;

/// <summary>
/// Keeps dead brain tissue available for surgery. The existing nonfunctional-brain state
/// prevents speech, movement and revival until the installed brain has positive integrity.
/// </summary>
public sealed partial class SurgicalBrainDeathSystem : EntitySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TraumaSystem _trauma = default!;

    [SubscribeLocalEvent]
    private void OnDestruction(Entity<TreatableBrainComponent> ent, ref OrganDestructionAttemptEvent args)
    {
        args.Cancelled = true;
        Refresh(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnIntegrity(Entity<TreatableBrainComponent> ent, ref OrganIntegrityChangedEvent args)
        => Refresh(ent.Owner);

    [SubscribeLocalEvent(after: [typeof(BrainSystem)])]
    private void OnInserted(Entity<TreatableBrainComponent> ent, ref OrganGotInsertedEvent args)
        // BodySystem assigns Organ.Body after this event; its target is authoritative during insertion.
        => Refresh(ent.Owner, args.Target);

    [SubscribeLocalEvent(after: [typeof(BrainSystem)])]
    private void OnRemoved(Entity<TreatableBrainComponent> ent, ref OrganGotRemovedEvent args)
    {
        if (_net.IsServer && TryComp<SurgicalBrainDeathComponent>(args.Target, out var dead) && dead.Brain == ent.Owner)
            RemComp<SurgicalBrainDeathComponent>(args.Target);
        // The brain is now missing, so BrainSystem's Debrained state must remain on the old body.
    }

    [SubscribeLocalEvent]
    private void OnShock(Entity<SurgicalBrainDeathComponent> ent, ref DefibrillatorTreatmentEvent args)
    {
        args.CanRevive = false;
        if (args.IsOriginal)
            _popup.PopupEntity(Loc.GetString("surgery-brain-dead-cannot-revive"), ent, args.User);
    }

    [SubscribeLocalEvent]
    private void OnDiagnostics(Entity<SurgicalBrainDeathComponent> ent, ref HealthAnalyzerPopulateEvent args)
        => args.Conditions.Add(Loc.GetString("surgery-brain-dead-diagnosis"));

    [SubscribeLocalEvent(before: [typeof(Content.Medical.Shared.Body.DebrainedSystem)])]
    private void OnRejuvenate(Entity<SurgicalBrainDeathComponent> ent, ref RejuvenateEvent args)
    {
        if (!_net.IsServer || !TryComp<InternalChildOrganComponent>(ent.Comp.Brain, out var brain))
            return;

        foreach (var key in brain.IntegrityModifiers.Keys.ToList())
            _trauma.TryRemoveOrganDamageModifier((ent.Comp.Brain, brain), key.Item2, key.Item1);
    }

    private void Refresh(EntityUid brain, EntityUid? insertedBody = null)
    {
        if (!_net.IsServer || !TryComp<InternalChildOrganComponent>(brain, out var organ) ||
            (insertedBody ?? _body.GetBody(brain)) is not { } body)
            return;

        if (organ.OrganIntegrity <= 0)
        {
            var dead = EnsureComp<SurgicalBrainDeathComponent>(body);
            dead.Brain = brain;
            Dirty(body, dead);
            EnsureComp<DebrainedComponent>(body);
            _mobState.ChangeMobState(body, MobState.Dead);
        }
        else if (TryComp<SurgicalBrainDeathComponent>(body, out var dead) && dead.Brain == brain)
        {
            RemComp<SurgicalBrainDeathComponent>(body);
            RemComp<DebrainedComponent>(body);
        }
    }
}
