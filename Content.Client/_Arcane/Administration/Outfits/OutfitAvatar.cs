using System.Numerics;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Client._Arcane.Administration.Outfits;

/// <summary>
/// A rotating local mannequin; previewing equipment never sends a gameplay request.
/// </summary>
public sealed partial class OutfitAvatar : BoxContainer
{
    private static readonly Direction[] Directions = [Direction.South, Direction.East, Direction.North, Direction.West];

    [Dependency] private IEntityManager _entities = default!;
    private readonly ProfilePreviewSpriteView _sprite;
    private readonly ContainerButton _left;
    private readonly ContainerButton _right;
    private readonly Label _facing;
    private int _direction;

    public OutfitAvatar()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 5;

        var stage = new PanelContainer { VerticalExpand = true, MinHeight = 210, StyleClasses = { "PanelBackgroundBaseDark" } };
        _sprite = new ProfilePreviewSpriteView { Scale = new Vector2(6), OverrideDirection = Directions[0] };
        stage.AddChild(_sprite);
        AddChild(stage);

        var controls = new BoxContainer { HorizontalAlignment = HAlignment.Center, SeparationOverride = 4 };
        _left = RotationButton("rotate_ccw");
        _right = RotationButton("rotate_cw");
        _facing = new Label { MinWidth = 82, Align = Label.AlignMode.Center };
        controls.AddChild(_left);
        controls.AddChild(_facing);
        controls.AddChild(_right);
        AddChild(controls);
        _left.OnPressed += _ => Rotate(-1);
        _right.OnPressed += _ => Rotate(1);
        Relocalize();
    }

    private ContainerButton RotationButton(string icon)
    {
        var button = new ContainerButton { MinSize = new(38, 25), StyleClasses = { ContainerButton.StyleClassButton } };
        var sprite = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/" + icon + ".svg.192dpi.png"));
        button.AddChild(new TextureRect
        {
            Texture = _entities.System<SpriteSystem>().Frame0(sprite),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            Margin = new(5),
            MouseFilter = MouseFilterMode.Ignore,
        });
        return button;
    }

    public void Relocalize()
    {
        _left.ToolTip = Loc.GetString("arcane-outfit-turn-left");
        _right.ToolTip = Loc.GetString("arcane-outfit-turn-right");
        _facing.Text = Loc.GetString("arcane-outfit-facing-" + _direction);
    }

    private void Rotate(int step)
    {
        _direction = (_direction + step + Directions.Length) % Directions.Length;
        _sprite.OverrideDirection = Directions[_direction];
        Relocalize();
    }

    public void Show(HumanoidCharacterProfile profile, IEnumerable<OutfitItemSelection> loadout, OutfitHandSlot[] handSlots)
    {
        _sprite.LoadPreview(profile, showClothes: false, showUnderwear: false);
        var dummy = _sprite.PreviewDummy;
        var inventory = _entities.System<InventorySystem>();
        var hands = _entities.System<SharedHandsSystem>();
        if (handSlots.Length > 0)
        {
            _entities.EnsureComponent<HandsComponent>(dummy);
            foreach (var hand in handSlots)
                hands.AddHand(dummy, hand.Id, hand.Location);
        }

        foreach (var selection in loadout)
        {
            var entity = _entities.Spawn(selection.Prototype, MapCoordinates.Nullspace);
            var equipped = selection.Hand
                ? hands.TryPickup(dummy, entity, selection.Slot, checkActionBlocker: false, animate: false)
                : inventory.TryEquip(dummy, entity, selection.Slot, silent: true, force: true);
            if (!equipped)
                _entities.DeleteEntity(entity);
        }
    }
}
