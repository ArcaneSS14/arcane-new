using Content.Client.UserInterface.Fragments;
using Content.Shared.Mech;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Arcane.Client.Mech;

public sealed partial class MechIonThrusterUi : UIFragment
{
    private BoxContainer? _fragment;
    private Button? _toggle;
    private bool _enabled;

    public override Control GetUIFragmentRoot() => _fragment!;

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        if (fragmentOwner is not { } equipment)
            return;

        var netEquipment = IoCManager.Resolve<IEntityManager>().GetNetEntity(equipment);
        _fragment = new LocalizedMechPanel(RefreshText);
        _toggle = new Button { Disabled = true };
        _fragment.AddChild(_toggle);
        _toggle.OnPressed += _ => userInterface.SendMessage(new MechIonThrusterToggleMessage(netEquipment));
        RefreshText();
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not MechIonThrusterUiState drive || _toggle is null)
            return;

        _enabled = drive.Enabled;
        _toggle.Disabled = false;
        RefreshText();
    }

    private void RefreshText()
    {
        if (_toggle is not null)
        {
            _toggle.Text = Loc.GetString(_enabled
                ? "arcane-mech-ion-thruster-disable"
                : "arcane-mech-ion-thruster-enable");
        }
    }
}
