using Content.Client.UserInterface.Fragments;
using Content.Shared.Mech;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Arcane.Client.Mech;

public sealed partial class MechExtinguisherUi : UIFragment
{
    private BoxContainer? _fragment;
    private Label? _water;
    private Button? _spray;
    private Button? _refill;
    private MechExtinguisherUiState? _state;

    public override Control GetUIFragmentRoot() => _fragment!;

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        if (fragmentOwner is not { } equipment)
            return;

        var netEquipment = IoCManager.Resolve<IEntityManager>().GetNetEntity(equipment);
        _fragment = new LocalizedMechPanel(RefreshText) { Orientation = BoxContainer.LayoutOrientation.Vertical };
        _water = new Label();
        _spray = new Button { Disabled = true };
        _refill = new Button { Disabled = true };
        var buttons = new BoxContainer { SeparationOverride = 6 };
        buttons.AddChild(_spray);
        buttons.AddChild(_refill);
        _fragment.AddChild(_water);
        _fragment.AddChild(buttons);
        _spray.OnPressed += _ =>
            userInterface.SendMessage(new MechExtinguisherUiMessage(netEquipment, MechExtinguisherCommand.Spray));
        RefreshText();
        _refill.OnPressed += _ =>
            userInterface.SendMessage(new MechExtinguisherUiMessage(netEquipment, MechExtinguisherCommand.Refill));
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not MechExtinguisherUiState extinguisher || _water is null || _spray is null || _refill is null)
            return;

        _state = extinguisher;
        RefreshText();
        _spray.Disabled = extinguisher.Volume < extinguisher.ShotCost;
        _refill.Disabled = extinguisher.Volume >= extinguisher.Capacity;
    }

    private void RefreshText()
    {
        if (_spray is null || _refill is null || _water is null)
            return;

        _spray.Text = Loc.GetString("arcane-mech-extinguisher-spray");
        _refill.Text = Loc.GetString("arcane-mech-extinguisher-refill");
        if (_state is { } state)
            _water.Text = Loc.GetString("arcane-mech-extinguisher-water",
                ("volume", state.Volume.ToString()), ("capacity", state.Capacity.ToString()));
    }
}
