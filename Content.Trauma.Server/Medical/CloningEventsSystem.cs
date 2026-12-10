// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Cloning;
using Content.Server.Cloning.Components;
using Content.Server.Medical.Components;
using Content.Shared.DeviceLinking.Events;
using Content.Trauma.Common.Medical;
using Robust.Shared.Containers;

// Arcane-Start
using Content.Shared.DeviceLinking;
using Content.Trauma.Shared.Genetics.Console;
// Arcane-End

namespace Content.Trauma.Server.Medical;

/// <summary>
/// Connect cloning console to events.
/// Also handles scanner port connected event for completion
/// </summary>
public sealed partial class CloningEventsSystem : EntitySystem
{
    [Dependency] private CloningConsoleSystem _cloningConsole = default!;
    [Dependency] private SharedDeviceLinkSystem _deviceLinks = default!; // Arcane

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MedicalScannerComponent, MapInitEvent>(OnMapInit); // Arcane
        SubscribeLocalEvent<MedicalScannerComponent, NewLinkEvent>(OnNewLink);
        SubscribeLocalEvent<MedicalScannerComponent, EntInsertedIntoContainerMessage>(OnSubjectInserted);
        SubscribeLocalEvent<MedicalScannerComponent, EntRemovedFromContainerMessage>(OnSubjectRemoved);

        SubscribeLocalEvent<CloningConsoleComponent, ScannerConnectedEvent>(OnScannerConnected);
        SubscribeLocalEvent<CloningConsoleComponent, ScannerDisconnectedEvent>(OnScannerDisconnected);
    }

    private void OnNewLink(Entity<MedicalScannerComponent> ent, ref NewLinkEvent args)
    {
        if (args.Sink != ent.Owner || args.SinkPort != MedicalScannerComponent.ScannerPort || args.SourcePort != CloningConsoleComponent.ScannerPort)
            return;

        // Arcane-Start
        // Keep the physical links, but only the selected scanner may restore this console.
        var anchored = Transform(ent).Anchored;
        foreach (var scanner in _deviceLinks.GetLinkedSinks(args.Source, CloningConsoleComponent.ScannerPort))
        {
            if (scanner == ent.Owner ||
                !TryComp<MedicalScannerComponent>(scanner, out var previous) ||
                previous.ConnectedConsole != args.Source)
                continue;

            previous.ConnectedConsole = null;
            if (!anchored)
            {
                var disconnect = new ScannerDisconnectedEvent(scanner);
                RaiseLocalEvent(args.Source, ref disconnect);
            }
        }

        ConnectScanner(ent, args.Source);
    }

    private void OnMapInit(Entity<MedicalScannerComponent> ent, ref MapInitEvent args)
    {
        RestoreConnectedConsole(ent);
    }

    private void RestoreConnectedConsole(Entity<MedicalScannerComponent> ent)
    {
        if (ent.Comp.ConnectedConsole != null || !TryComp<DeviceLinkSinkComponent>(ent, out var sink))
            return;

        foreach (var source in sink.LinkedSources)
        {
            if (!_deviceLinks.GetLinks(source, ent).Contains((CloningConsoleComponent.ScannerPort, MedicalScannerComponent.ScannerPort)))
                continue;

            if (HasOtherSelectedScanner(source, ent.Owner))
                continue;

            ConnectScanner(ent, source);
            break;
        }
    }

    private bool HasOtherSelectedScanner(EntityUid console, EntityUid scanner)
    {
        var activeScanner = CompOrNull<GeneticsScannerComponent>(console)?.Scanner
            ?? CompOrNull<CloningConsoleComponent>(console)?.GeneticScanner;
        if (activeScanner is { } active && active != scanner)
            return true;

        // Unanchoring clears the console's active scanner, not the scanner's selection.
        foreach (var linked in _deviceLinks.GetLinkedSinks(console, CloningConsoleComponent.ScannerPort))
        {
            if (linked != scanner && CompOrNull<MedicalScannerComponent>(linked)?.ConnectedConsole == console)
                return true;
        }

        return false;
    }

    private void ConnectScanner(Entity<MedicalScannerComponent> ent, EntityUid console)
    {
        // Arcane-End
        // cloning console does this too but there's no harm
        // Arcane-Start
        if (ent.Comp.ConnectedConsole is { } oldConsole && oldConsole != console && !TerminatingOrDeleted(oldConsole))
        {
            var disconnect = new ScannerDisconnectedEvent(ent.Owner);
            RaiseLocalEvent(oldConsole, ref disconnect);
        }
        // Arcane-End

        ent.Comp.ConnectedConsole = console; // Arcane-Edit: args.Source > console

        // Arcane-Start
        if (!Transform(ent).Anchored)
        {
            var disconnect = new ScannerDisconnectedEvent(ent.Owner);
            RaiseLocalEvent(console, ref disconnect);
            return;
        }

        // Arcane-End

        var ev = new ScannerConnectedEvent(ent.Owner);
        RaiseLocalEvent(console, ref ev); // Arcane-Edit: args.Source > console

        // Arcane-Start
        if (ent.Comp.BodyContainer.ContainedEntity is { } subject)
        {
            var inserted = new ScannerInsertedEvent(ent.Owner, subject);
            RaiseLocalEvent(console, ref inserted);
        }
        // Arcane-End
    }

    private void OnSubjectInserted(Entity<MedicalScannerComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        // Arcane-Edit-Start: validate container, restore saved links on pre-initialized maps, and ignore unanchored insertions
        if (args.Container != ent.Comp.BodyContainer)
            return;

        RestoreConnectedConsole(ent);

        if (ent.Comp.ConnectedConsole is not {} console || !Transform(ent).Anchored)
            return;
        // Arcane-Edit-End

        var ev = new ScannerInsertedEvent(ent, args.Entity);
        RaiseLocalEvent(console, ref ev);
    }

    private void OnSubjectRemoved(Entity<MedicalScannerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        // Arcane-Edit-Start: restore saved links on pre-initialized maps before checking ConnectedConsole
        if (args.Container != ent.Comp.BodyContainer)
            return;

        RestoreConnectedConsole(ent);

        if (ent.Comp.ConnectedConsole is not {} console)
            return;
        // Arcane-Edit-End

        var ev = new ScannerEjectedEvent(ent, args.Entity);
        RaiseLocalEvent(console, ref ev);
    }

    private void OnScannerConnected(Entity<CloningConsoleComponent> ent, ref ScannerConnectedEvent args)
    {
        ent.Comp.GeneticScanner = args.Scanner; // Arcane
        _cloningConsole.RecheckConnections(ent, ent.Comp.CloningPod, args.Scanner, ent);
    }

    private void OnScannerDisconnected(Entity<CloningConsoleComponent> ent, ref ScannerDisconnectedEvent args)
    {
        // Arcane-Start
        if (ent.Comp.GeneticScanner != args.Scanner)
            return;

        ent.Comp.GeneticScanner = null;
        // Arcane-End
        _cloningConsole.UpdateUserInterface(ent, ent);
    }
}
