// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Trauma.Shared.Botany.PlantAnalyzer;
// Arcane-Start
using Content.Arcane.Client.Botany;
using Content.Arcane.Shared.Botany;
// Arcane-End

namespace Content.Trauma.Client.Botany.PlantAnalyzer.UI;

public sealed partial class PlantAnalyzerBUI(EntityUid owner, Enum key) : BoundUserInterface(owner, key)
{
    [ViewVariables]
    private PlantAnalyzerWindow? _window;
    private PlantAnalyzerReportControl? _arcaneReport; // Arcane

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<PlantAnalyzerWindow>();
        // Arcane-Start
        _arcaneReport = new PlantAnalyzerReportControl();
        _window.AddScanSummary(_arcaneReport);
        if (State is PlantAnalyzerReportState report)
            _arcaneReport.UpdateState(report);
        // Arcane-End
        _window.OnSetMode += mode => SendPredictedMessage(new PlantAnalyzerSetMode(mode));
        _window.OnSelectGene += i => SendPredictedMessage(new PlantAnalyzerSetGeneIndex(i, false));
        _window.OnSelectEntry += i => SendPredictedMessage(new PlantAnalyzerSetGeneIndex(i, true));
        _window.OnDeleteEntry += () => SendPredictedMessage(new PlantAnalyzerDeleteDatabankEntry());
        _window.SetOwner(Owner);
        _window.OpenCenteredLeft();
    }

    // Arcane-Start: directed tray observations supplement the native genetic component.
    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is PlantAnalyzerReportState report)
            _arcaneReport?.UpdateState(report);
    }
    // Arcane-End
}
