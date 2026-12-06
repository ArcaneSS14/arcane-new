using Content.Client.Resources;
using Content.Shared.Roles;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Systems.Ghost.Controls;

public sealed partial class GhostTargetWindow
{
    // Match the old Arcane ghost-warp palette, not department text colors.
    private static readonly Color LocationWarpColor = Color.FromHex("#9BA3A8");
    private static readonly Color AntagonistWarpColor = Color.FromHex("#B85A63");

    private static readonly Dictionary<string, Color> DepartmentWarpColors = new()
    {
        ["CentralCommand"] = Color.FromHex("#57B85E"),
        ["Command"] = Color.FromHex("#4F8FD6"),
        ["Security"] = Color.FromHex("#D65353"),
        ["Medical"] = Color.FromHex("#60B7E4"),
        ["Engineering"] = Color.FromHex("#D6B93F"),
        ["Cargo"] = Color.FromHex("#D99038"),
        ["Science"] = Color.FromHex("#B15AB5"),
        ["Silicon"] = Color.FromHex("#39B9AD"),
        ["Civilian"] = Color.FromHex("#79B58F"),
        ["Service"] = Color.FromHex("#79B58F"),
        ["Legal"] = Color.FromHex("#EB6B8D"),
        ["Justice"] = Color.FromHex("#D85A7B"),
        ["Specific"] = LocationWarpColor,
        ["GhostRoles"] = LocationWarpColor,
    };

    private static Color GetDepartmentWarpColor(DepartmentPrototype department) =>
        DepartmentWarpColors.GetValueOrDefault(department.ID, department.Color);

    private sealed record WarpButtonStyle(StyleBox Normal, StyleBox Hovered, StyleBox Pressed, StyleBox Disabled)
    {
        public static WarpButtonStyle Create(IResourceCache resources, Color color)
        {
            var fill = resources.GetTexture("/Textures/Interface/Nano/button.svg.96dpi.png");
            var border = resources.GetTexture("/Textures/_Arcane/Interface/button_bordered.svg.96dpi.png");
            return new WarpButtonStyle(
                CreateBox(fill, color.WithAlpha(0.52f)),
                CreateBox(border, color),
                CreateBox(border, color.WithAlpha(0.82f)),
                CreateBox(fill, color.WithAlpha(0.24f)));
        }

        private static StyleBoxTexture CreateBox(Texture texture, Color color)
        {
            var box = new StyleBoxTexture { Texture = texture, Modulate = color };
            box.SetPatchMargin(StyleBox.Margin.All, 10);
            box.SetContentMarginOverride(StyleBox.Margin.Horizontal, 14);
            box.SetContentMarginOverride(StyleBox.Margin.Vertical, 4);
            return box;
        }
    }

    private sealed class ColoredWarpButton : Button
    {
        private readonly WarpButtonStyle? _style;

        public ColoredWarpButton(WarpButtonStyle style)
        {
            _style = style;
            StyleBoxOverride = style.Normal;
            ModulateSelfOverride = Color.White;
        }

        protected override void DrawModeChanged()
        {
            base.DrawModeChanged();
            if (_style is not { } style)
                return;

            StyleBoxOverride = DrawMode switch
            {
                DrawModeEnum.Hover => style.Hovered,
                DrawModeEnum.Pressed => style.Pressed,
                DrawModeEnum.Disabled => style.Disabled,
                _ => style.Normal,
            };
        }
    }
}
