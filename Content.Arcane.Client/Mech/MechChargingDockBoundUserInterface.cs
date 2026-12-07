using Content.Arcane.Shared.Mech;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.Mech;

[UsedImplicitly]
public sealed class MechChargingDockBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private MechChargingDockWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<MechChargingDockWindow>();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is MechChargingDockUiState dock)
            _window?.UpdateReadings(dock);
    }
}
