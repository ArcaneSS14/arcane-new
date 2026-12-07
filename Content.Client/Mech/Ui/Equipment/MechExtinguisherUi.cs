// Arcane-Start
using Content.Client.UserInterface.Fragments;
using Content.Shared.Mech;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Mech.Ui.Equipment;

public sealed partial class MechExtinguisherUi : UIFragment
{
    private BoxContainer? _fragment;
    private Label? _water;
    private Button? _spray;
    private Button? _refill;

    public override Control GetUIFragmentRoot() => _fragment!;

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        if (fragmentOwner is not { } equipment)
            return;

        var netEquipment = IoCManager.Resolve<IEntityManager>().GetNetEntity(equipment);
        _fragment = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        _water = new Label();
        _spray = new Button { Text = Loc.GetString("arcane-mech-extinguisher-spray"), Disabled = true };
        _refill = new Button { Text = Loc.GetString("arcane-mech-extinguisher-refill"), Disabled = true };
        var buttons = new BoxContainer { SeparationOverride = 6 };
        buttons.AddChild(_spray);
        buttons.AddChild(_refill);
        _fragment.AddChild(_water);
        _fragment.AddChild(buttons);
        _spray.OnPressed += _ =>
            userInterface.SendMessage(new MechExtinguisherUiMessage(netEquipment, MechExtinguisherCommand.Spray));
        _refill.OnPressed += _ =>
            userInterface.SendMessage(new MechExtinguisherUiMessage(netEquipment, MechExtinguisherCommand.Refill));
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not MechExtinguisherUiState extinguisher || _water is null || _spray is null || _refill is null)
            return;

        _water.Text = Loc.GetString("arcane-mech-extinguisher-water",
            ("volume", extinguisher.Volume.ToString()), ("capacity", extinguisher.Capacity.ToString()));
        _spray.Disabled = extinguisher.Volume < extinguisher.ShotCost;
        _refill.Disabled = extinguisher.Volume >= extinguisher.Capacity;
    }
}
// Arcane-End
