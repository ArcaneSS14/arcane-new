// Arcane-Start
using Content.Client.UserInterface.Fragments;
using Content.Shared._Arcane.Mech;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Mech.Ui.Equipment;

public sealed partial class MountedRcdUi : UIFragment
{
    private BoxContainer? _fragment;

    public override Control GetUIFragmentRoot() => _fragment!;

    public override void UpdateState(BoundUserInterfaceState state)
    {
    }

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        if (fragmentOwner is not { } owner)
            return;

        var module = IoCManager.Resolve<IEntityManager>().GetNetEntity(owner);
        _fragment = new BoxContainer { SeparationOverride = 6 };
        var blueprint = new Button { Text = Loc.GetString("arcane-mech-rcd-blueprints") };
        var rotate = new Button { Text = Loc.GetString("arcane-mech-rcd-rotate") };
        _fragment.AddChild(blueprint);
        _fragment.AddChild(rotate);
        blueprint.OnPressed += _ => userInterface.SendMessage(
            new MountedRcdControlMessage(module, MountedRcdControl.OpenBlueprints));
        rotate.OnPressed += _ => userInterface.SendMessage(new MountedRcdControlMessage(module, MountedRcdControl.Rotate));
    }
}
// Arcane-End
