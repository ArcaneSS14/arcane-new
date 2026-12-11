using Content.Client.UserInterface.Fragments;
using Content.Shared.Mech;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Arcane.Client.Mech;

public sealed partial class MechPlasmaGeneratorUi : UIFragment
{
    private BoxContainer? _fragment;
    private Label? _fuel;
    private Button? _toggle;
    private MechPlasmaGeneratorUiState? _state;

    public override Control GetUIFragmentRoot() => _fragment!;

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        if (fragmentOwner is not { } equipment)
            return;

        var netEquipment = IoCManager.Resolve<IEntityManager>().GetNetEntity(equipment);
        _fragment = new LocalizedMechPanel(RefreshText) { Orientation = BoxContainer.LayoutOrientation.Vertical };
        _fuel = new Label();
        _toggle = new Button { Disabled = true };
        _fragment.AddChild(_fuel);
        _fragment.AddChild(_toggle);
        _toggle.OnPressed += _ => userInterface.SendMessage(new MechPlasmaGeneratorToggleMessage(netEquipment));
        RefreshText();
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not MechPlasmaGeneratorUiState generator || _toggle is null)
            return;

        _state = generator;
        _toggle.Disabled = !generator.Active && !generator.CanStart;
        RefreshText();
    }

    private void RefreshText()
    {
        if (_fuel is null || _toggle is null)
            return;

        _toggle.Text = Loc.GetString(_state?.Active == true
            ? "arcane-mech-plasma-generator-stop"
            : "arcane-mech-plasma-generator-start");
        if (_state is { } generator)
            _fuel.Text = Loc.GetString("arcane-mech-plasma-generator-fuel", ("percent", generator.FuelPercent));
    }
}
