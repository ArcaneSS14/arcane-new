using Content.Arcane.Shared.Chemistry;
using Content.Client.UserInterface.Controls;

namespace Content.Arcane.Client.Chemistry;

/// <summary>
/// Receives the server-selected catalog and opens the local terminal.
/// </summary>
public sealed class NanoChemBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private NanoChemWindow? _window;
    private uint _session;

    protected override void Open()
    {
        if (_window is { IsOpen: true })
            return;

        base.Open();
        _window = this.CreateWindow<NanoChemWindow>();
        _window.SetGuidebookFromEntity(EntMan, Owner);
        _window.WorkspaceChanged += workspace => SendMessage(new NanoChemSaveWorkspaceMessage(_session, workspace));
        _window.CatalogPositionChanged += position => SendMessage(new NanoChemSaveCatalogPositionMessage(_session,
            position.CatalogQuery, position.CatalogOffset, position.CatalogReagent));
        _window.SettingsChanged += settings => SendMessage(new NanoChemSaveSettingsMessage(_session, settings));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _window?.CancelPresetOperation();

        base.Dispose(disposing);
        _window = null;
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is NanoChemSettingsAcknowledgedMessage reply && reply.Session == _session)
            _window?.SetAuthoritativeSettings(reply.Settings, reply.CanEdit);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not NanoChemUiState catalog)
            return;

        _session = catalog.Session;
        _window?.SetCatalog(catalog);
    }
}
