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
using Content.Server.Polymorph.Systems;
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
        SubscribeLocalEvent<CorticalBorerInfestedComponent, EntityTerminatingEvent>(OnHostTerminating,
            before: [typeof(MindSystem)], after: [typeof(PolymorphSystem)]);
        SubscribeLocalEvent<CorticalBorerInfestedComponent, ComponentShutdown>(OnInfestedShutdown);
        SubscribeLocalEvent<CorticalBorerInfestedComponent, EntRemovedFromContainerMessage>(OnControlHolderRemoved);
    }

    private void OnInit(Entity<CorticalBorerInfestedComponent> infested, ref MapInitEvent args)
    {
        infested.Comp.ControlContainer = _container.EnsureContainer<Container>(infested, "ControlContainer");
        infested.Comp.InfestationContainer = _container.EnsureContainer<Container>(infested, CorticalBorerInfestedComponent.InfestationContainerId);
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

        if (TryGetBorer(infected, out _))
            _borer.TryEjectBorer(infected.Comp.Borer, force: true);
    }

    private void OnMindAdded(Entity<CorticalBorerInfestedComponent> infested, ref MindAddedMessage args)
    {
        if (TryGetBorer(infested, out _))
            _borer.CancelWillingHostRequest(infested.Comp.Borer.Owner);
    }

    private void OnMindRemoved(EntityUid host, CorticalBorerInfestedComponent infested, MindRemovedMessage args)
    {
        if (!TryGetBorer((host, infested), out var borerComp))
            return;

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

            if (TryComp<MindContainerComponent>(host, out var mindContainer) && mindContainer.Mind == departingMind)
                return;

            _borer.EndControl((host, current), restoreBorerMind: false);
            _borer.TryEjectBorer(current.Borer, force: true);
        });
    }

    private void OnHostTerminating(Entity<CorticalBorerInfestedComponent> infected, ref EntityTerminatingEvent args)
    {
        if (TerminatingOrDeleted(infected.Comp.Borer))
            return;

        _borer.HandleHostTerminating(infected);
    }

    private void OnControlHolderRemoved(EntityUid host, CorticalBorerInfestedComponent infested, EntRemovedFromContainerMessage args)
    {
        if (args.Container != infested.ControlContainer || infested.ControlContainer.ContainedEntities.Count != 0 ||
            !TryGetBorer((host, infested), out var borerComp) || !borerComp.ControllingHost ||
            infested.OriginalMindId is null)
            return;

        _borer.EndControl((host, infested), detachedHolder: args.Entity);
        _borer.TryEjectBorer(infested.Borer, force: true);
    }

    private void OnInfestedShutdown(Entity<CorticalBorerInfestedComponent> infected, ref ComponentShutdown args)
    {
        if (TryGetBorer(infected, out _))
            _borer.TryEjectBorer(infected.Comp.Borer, force: true);
    }

    private bool TryGetBorer(Entity<CorticalBorerInfestedComponent> infected, [NotNullWhen(true)] out CorticalBorerComponent? borerComp)
    {
        borerComp = null;

        if (TerminatingOrDeleted(infected.Comp.Borer))
            return false;

        return TryComp(infected.Comp.Borer, out borerComp) && borerComp.Host == infected.Owner;
    }
}
