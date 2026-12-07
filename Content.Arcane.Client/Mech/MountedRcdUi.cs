using Content.Client.UserInterface.Fragments;
using Content.Shared._Arcane.Mech;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Arcane.Client.Mech;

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
        var blueprint = new Button();
        var rotate = new Button();
        void RefreshText()
        {
            blueprint.Text = Loc.GetString("arcane-mech-rcd-blueprints");
            rotate.Text = Loc.GetString("arcane-mech-rcd-rotate");
        }

        _fragment = new LocalizedMechPanel(RefreshText) { SeparationOverride = 6 };
        RefreshText();
        _fragment.AddChild(blueprint);
        _fragment.AddChild(rotate);
        blueprint.OnPressed += _ => userInterface.SendMessage(
            new MountedRcdControlMessage(module, MountedRcdControl.OpenBlueprints));
        rotate.OnPressed += _ => userInterface.SendMessage(new MountedRcdControlMessage(module, MountedRcdControl.Rotate));
    }
}
