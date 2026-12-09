using Content.Shared._Arcane.Chemistry;
using Robust.Client.UserInterface;

namespace Content.Client._Arcane.Chemistry;

/// <summary>
/// Opens the local planner without exchanging recipes or amounts with the game server.
/// </summary>
public sealed class ChemCalculatorBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private ChemCalculatorWindow? _window;

    protected override void Open()
    {
        if (_window is { IsOpen: true })
            return;

        base.Open();
        _window = this.CreateWindow<ChemCalculatorWindow>();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is ChemCalculatorUiState catalog)
            _window?.SetCatalog(catalog);
    }
}
