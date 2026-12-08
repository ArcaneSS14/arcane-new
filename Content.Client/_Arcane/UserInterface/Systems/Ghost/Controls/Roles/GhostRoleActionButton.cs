using System.Numerics;
using Content.Client.UserInterface.Controls.FancyTree;
using Content.Shared.Ghost.Roles;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Systems.Ghost.Controls.Roles;

/// <summary>
/// Draws an outlined action segment with the same spacing in every theme.
/// </summary>
public sealed class GhostRoleActionButton : Button
{
    private GhostRoleMenuCategory _category = GhostRoleMenuCategory.Other;
    private StyleBoxTexture? _template;
    private OutlinedActionBox? _box;
    private TextureRect? _disclosureIcon;

    public GhostRoleActionButton()
    {
        ModulateSelfOverride = Color.White;
    }

    /// <summary>
    /// Sets the shared category accent for the action group.
    /// </summary>
    public void SetCategory(GhostRoleMenuCategory category)
    {
        _category = category;
        UpdateColors();
    }

    internal void SetDisclosure(bool expanded, string label)
    {
        if (_disclosureIcon == null)
        {
            _disclosureIcon = new TextureRect
            {
                SetSize = new Vector2(12),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            };

            var caption = new BoxContainer
            {
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
                SeparationOverride = 6,
                MouseFilter = MouseFilterMode.Ignore,
            };
            RemoveChild(Label);
            caption.AddChild(_disclosureIcon);
            caption.AddChild(Label);
            AddChild(caption);
        }

        Text = label;
        _disclosureIcon.TexturePath = expanded ? FancyTree.DefaultIconExpanded : FancyTree.DefaultIconCollapsed;
    }

    protected override void StylePropertiesChanged()
    {
        base.StylePropertiesChanged();

        if (!TryGetStyleProperty<StyleBox>(StylePropertyStyleBox, out var style) || style is not StyleBoxTexture template)
        {
            _template = null;
            _box = null;
            StyleBoxOverride = null;
            return;
        }

        if (!ReferenceEquals(_template, template))
        {
            _template = template;
            _box = new OutlinedActionBox(template);
            StyleBoxOverride = _box;
            InvalidateMeasure();
        }

        UpdateColors();
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        UpdateColors();
    }

    private void UpdateColors()
    {
        if (_box == null)
            return;

        var palettes = GhostRoleMenuPalettes.Resolve(this);
        (_box.Fill, _box.Outline) = palettes.ButtonColors(_category, DrawMode, Pressed, continuousOutline: true);
    }

    private sealed class OutlinedActionBox : StyleBoxTexture
    {
        public Color Fill;
        public Color Outline;

        public OutlinedActionBox(StyleBoxTexture texture) : base(texture)
        {
            Mode = texture.Mode;
            // Stock and sponsor textures use different padding. Keep the gaps consistent.
            PaddingLeft = PaddingRight = 1;
        }

        protected override void DoDraw(DrawingHandleScreen handle, UIBox2 box, float uiScale)
        {
            // The stock texture is the mask for both layers, so hover never changes the slants or layout.
            Modulate = Outline;
            base.DoDraw(handle, box, uiScale);

            var border = MathF.Max(1f, MathF.Round(uiScale));
            if (box.Width <= 2 * border || box.Height <= 2 * border)
                return;

            Modulate = Fill;
            var inner = new UIBox2(box.Left + border, box.Top + border, box.Right - border, box.Bottom - border);
            base.DoDraw(handle, inner, uiScale);
        }
    }
}
