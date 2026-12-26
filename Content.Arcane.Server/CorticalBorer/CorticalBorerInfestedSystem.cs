// SPDX-FileCopyrightText: 2025 Coenx-flex
// SPDX-FileCopyrightText: 2025 Cojoke
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Arcane.Shared.CorticalBorer.Components;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Medical.Shared.Body;
using Content.Medical.Common.Body;
using Content.Shared.Examine;
using Content.Server.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Robust.Server.Containers;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.CorticalBorer;

public sealed partial class CorticalBorerInfestedSystem : EntitySystem
{
    [Dependency] private ContainerSystem _container = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private CorticalBorerSystem _borer = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        SubscribeLocalEvent<CorticalBorerInfestedComponent, MapInitEvent>(OnInit);
        SubscribeLocalEvent<CorticalBorerInfestedComponent, ExaminedEvent>(OnExaminedInfested);

        SubscribeLocalEvent<CorticalBorerInfestedComponent, OrganRemovedFromEvent>(OnOrganRemoved);
        SubscribeLocalEvent<CorticalBorerInfestedComponent, MobStateChangedEvent>(OnStateChange);
        SubscribeLocalEvent<CorticalBorerInfestedComponent, MindRemovedMessage>(OnMindRemoved);
        SubscribeLocalEvent<CorticalBorerInfestedComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<CorticalBorerInfestedComponent, EntityTerminatingEvent>(OnHostTerminating, before: [typeof(MindSystem)]);
    }

    private void OnInit(Entity<CorticalBorerInfestedComponent> infested, ref MapInitEvent args)
    {
        infested.Comp.ControlContainer = _container.EnsureContainer<Container>(infested, "ControlContainer");
        infested.Comp.InfestationContainer = _container.EnsureContainer<Container>(infested, "InfestationContainer");
    }

    private void OnExaminedInfested(Entity<CorticalBorerInfestedComponent> infected, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (!TryGetBorer(infected, out var borerComp) || !borerComp.ControllingHost)
            return;

        args.PushMarkup(Loc.GetString("cortical-borer-infested-examine"));

        if (args.Examined != args.Examiner)
            return;

        if (infected.Comp.ControlTimeEnd is { } cte)
        {
            var timeRemaining = Math.Floor((cte - _timing.CurTime).TotalSeconds);
            args.PushMarkup(Loc.GetString("infested-control-examined", ("timeremaining", timeRemaining)));
        }

        args.PushMarkup(Loc.GetString("cortical-borer-self-examine", ("chempoints", borerComp.ChemicalPoints)));
    }

    private void EndControlAndEject(Entity<CorticalBorerInfestedComponent> infected)
    {
        if (!TryGetBorer(infected, out var _))
            return;

        _borer.EndControl(infected);
        _borer.TryEjectBorer(infected.Comp.Borer);
    }

    private void OnStateChange(Entity<CorticalBorerInfestedComponent> infected, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        if (TryGetBorer(infected, out var borerComp) && borerComp.ControllingHost)
            _borer.EndControl(infected);
    }

    private void OnOrganRemoved(Entity<CorticalBorerInfestedComponent> infected, ref OrganRemovedFromEvent args)
    {
        if (!HasComp<BrainComponent>(args.Organ) &&
            (!TryComp<BodyPartComponent>(args.Organ, out var part) || part.PartType != BodyPartType.Head))
            return;

        EndControlAndEject(infected);
    }

    private void OnMindAdded(Entity<CorticalBorerInfestedComponent> infested, ref MindAddedMessage args)
    {
        if (TryGetBorer(infested, out var borerComp) && borerComp.Host == infested.Owner)
            _borer.CancelWillingHostRequest(infested.Comp.Borer.Owner);
    }

    private void OnMindRemoved(EntityUid host, CorticalBorerInfestedComponent infested, MindRemovedMessage args)
    {
        if (!TryGetBorer((host, infested), out var borerComp))
            return;

        if (borerComp.Host == host)
            _borer.CancelWillingHostRequest(infested.Borer.Owner);

        if (!borerComp.ControllingHost || args.Mind.Owner != infested.BorerMindId)
            return;

        var borer = infested.Borer.Owner;
        var departingMind = args.Mind.Owner;
        // TransferTo raises this before finishing session and mind-container attachment.
        Timer.Spawn(TimeSpan.Zero, () =>
        {
            if (TerminatingOrDeleted(host) ||
                !TryComp<CorticalBorerInfestedComponent>(host, out var current) ||
                current.Borer.Owner != borer || current.BorerMindId != departingMind ||
                !TryGetBorer((host, current), out var currentBorer) || !currentBorer.ControllingHost)
                return;

            _borer.EndControl((host, current), restoreBorerMind: false);
            _borer.TryEjectBorer(current.Borer);
        });
    }

    private void OnHostTerminating(Entity<CorticalBorerInfestedComponent> infected, ref EntityTerminatingEvent args)
    {
        if (TerminatingOrDeleted(infected.Comp.Borer))
            return;

        _borer.HandleHostTerminating(infected);
    }

    private bool TryGetBorer(Entity<CorticalBorerInfestedComponent> infected, [NotNullWhen(true)] out CorticalBorerComponent? borerComp)
    {
        borerComp = null;

        if (TerminatingOrDeleted(infected.Comp.Borer))
            return false;

        return TryComp(infected.Comp.Borer, out borerComp);
    }
}
