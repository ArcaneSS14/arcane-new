using Content.Client.Atmos.UI;
using Content.Client.Items;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Client.UserInterface.Systems.Atmos.GasTank; // Arcane

namespace Content.Client.Atmos.EntitySystems;

public sealed partial class GasTankSystem : SharedGasTankSystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GasTankComponent, AfterAutoHandleStateEvent>(OnGasTankState);

        Subs.ItemStatus<GasTankComponent>(entity => new TankPressureStatusControl(entity));
    }

    protected override void DeviceUpdated(Entity<GasTankComponent> entity, ref AtmosDeviceUpdateEvent args)
    {
        // Atmos not predicted :(
        throw new NotImplementedException();
    }

    private void OnGasTankState(Entity<GasTankComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (UI.TryGetOpenUi(ent.Owner, SharedGasTankUiKey.Key, out var bui))
        {
            bui.Update<GasTankBoundUserInterfaceState>();
        }
    }

    public override void UpdateUserInterface(Entity<GasTankComponent> ent)
    {
        if (UI.TryGetOpenUi<GasTankBoundUserInterface>(ent.Owner, SharedGasTankUiKey.Key, out var bui)) // Arcane-Edit: Untyped > Gas tank UI
        {
            bui.RefreshControls(forcePressure: true); // Arcane-Edit: Normal state update > Reset rejected input even while focused
        }
    }
}
