using Content.Client.UserInterface.Controls;
using Content.Shared._Arcane.Chemistry;
using Robust.Client.UserInterface;

namespace Content.Client._Arcane.Chemistry;

/// <summary>
/// Receives the server-selected catalog and opens the local terminal.
/// </summary>
public sealed class NanoChemBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private NanoChemWindow? _window;

    protected override void Open()
    {
        if (_window is { IsOpen: true })
            return;

        base.Open();
        _window = this.CreateWindow<NanoChemWindow>();
        _window.SetGuidebookFromEntity(EntMan, Owner);
        _window.WorkspaceChanged += workspace => SendMessage(new NanoChemSaveWorkspaceMessage(workspace));
        _window.SettingsChanged += settings => SendMessage(new NanoChemSaveSettingsMessage(settings));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is NanoChemUiState catalog)
            _window?.SetCatalog(catalog);
    }
}
