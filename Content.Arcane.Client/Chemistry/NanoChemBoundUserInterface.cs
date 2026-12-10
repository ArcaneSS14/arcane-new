using Content.Arcane.Shared.Chemistry;
using Content.Client.UserInterface.Controls;

namespace Content.Arcane.Client.Chemistry;

/// <summary>
/// Receives the server-selected catalog and opens the local terminal.
/// </summary>
public sealed class NanoChemBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private NanoChemWindow? _window;
    private uint _requestedSession;
    private uint _session;

    /// <summary>Whether this operator has received the initial private workspace.</summary>
    public bool WorkspaceReady => _session != 0 && _session == _requestedSession;

    protected override void Open()
    {
        if (_window is { IsOpen: true })
            return;

        base.Open();
        _window = this.CreateWindow<NanoChemWindow>();
        _window.SetGuidebookFromEntity(EntMan, Owner);
        _window.WorkspaceChanged += workspace =>
        {
            if (WorkspaceReady)
                SendMessage(new NanoChemSaveWorkspaceMessage(_session, workspace));
        };
        _window.CatalogPositionChanged += position =>
        {
            if (WorkspaceReady)
                SendMessage(new NanoChemSaveCatalogPositionMessage(_session,
                    position.CatalogQuery, position.CatalogOffset, position.CatalogReagent));
        };
        _window.SettingsChanged += settings =>
        {
            if (WorkspaceReady)
                SendMessage(new NanoChemSaveSettingsMessage(_session, settings));
        };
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
        switch (message)
        {
            case NanoChemUiState snapshot when snapshot.Session == _requestedSession && _requestedSession != 0:
                _session = snapshot.Session;
                _window?.SetCatalog(snapshot);
                break;
            case NanoChemSettingsAcknowledgedMessage reply when WorkspaceReady && reply.Session == _session:
                _window?.SetAuthoritativeSettings(reply.Settings, reply.CanEdit);
                break;
        }
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not NanoChemUiSession session || session.Session == _requestedSession)
            return;

        _requestedSession = session.Session;
        _session = 0;
        SendMessage(new NanoChemRequestSnapshotMessage(_requestedSession));
    }
}
