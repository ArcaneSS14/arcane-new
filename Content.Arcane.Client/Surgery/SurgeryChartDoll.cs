using Content.Medical.Common.Targeting;
using Robust.Shared.Input;

namespace Content.Arcane.Client.Surgery;

/// <summary>
/// Hit areas match the 32px medical status sprites, shown at six times their native size.
/// </summary>
public sealed class SurgeryChartDoll : Control
{
    public const int SpriteSize = 32;
    private const float Scale = 6;
    private static readonly ProtoId<ShaderPrototype> OutlineShader = "ArcaneSurgeryDollOutline";
    private static readonly Color Accent = SurgeryChartWindow.ChartAccent;
    private static readonly Color OpenedBorder = Color.FromHex("#1B1B1E");

    private readonly ShaderPrototype _outlinePrototype;
    private readonly Dictionary<(Vector4 Frame, bool Hovered), ShaderInstance> _outlines = new();

    internal static readonly (TargetBodyPart Part, string Category, UIBox2i Bounds)[] Slots =
    [
        (TargetBodyPart.Wings, "Wings", new(0, 0, 11, 10)),
        (TargetBodyPart.Tail, "Tail", new(0, 24, 11, 29)),
        (TargetBodyPart.Chest, "Torso", new(11, 10, 20, 22)),
        (TargetBodyPart.Head, "Head", new(12, 3, 19, 10)),
        (TargetBodyPart.RightLeg, "LegRight", new(11, 20, 15, 26)),
        (TargetBodyPart.LeftLeg, "LegLeft", new(16, 20, 20, 26)),
        (TargetBodyPart.RightFoot, "FootRight", new(9, 26, 15, 29)),
        (TargetBodyPart.LeftFoot, "FootLeft", new(16, 26, 22, 29)),
        (TargetBodyPart.RightArm, "ArmRight", new(7, 10, 12, 16)),
        (TargetBodyPart.LeftArm, "ArmLeft", new(19, 10, 24, 16)),
        (TargetBodyPart.RightHand, "HandRight", new(7, 16, 11, 20)),
        (TargetBodyPart.LeftHand, "HandLeft", new(20, 16, 24, 20)),
    ];

    private readonly Dictionary<TargetBodyPart, Control> _hitAreas = new();
    private readonly Dictionary<TargetBodyPart, Cell> _cells = new();
    private TargetBodyPart? _hover;

    public TargetBodyPart? Selected { get; set; }

    public event Action<TargetBodyPart>? OnPartPressed;

    public SurgeryChartDoll()
    {
        SetSize = new Vector2(SpriteSize * Scale);
        _outlinePrototype = IoCManager.Resolve<IPrototypeManager>().Index(OutlineShader);
        foreach (var (part, _, box) in Slots)
        {
            var area = new Control
            {
                MouseFilter = MouseFilterMode.Stop,
                DefaultCursorShape = CursorShape.Hand,
                HorizontalAlignment = HAlignment.Left,
                VerticalAlignment = VAlignment.Top,
                Margin = new Thickness(box.Left * Scale, box.Top * Scale, 0, 0),
                SetSize = new Vector2(box.Width, box.Height) * Scale,
                Visible = false,
            };

            area.OnMouseEntered += _ => _hover = part;
            area.OnMouseExited += _ =>
            {
                if (_hover == part)
                    _hover = null;
            };
            area.OnKeyBindDown += args =>
            {
                if (args.Function != EngineKeyFunctions.UIClick)
                    return;

                OnPartPressed?.Invoke(part);
                args.Handle();
            };
            _hitAreas.Add(part, area);
            AddChild(area);
        }
    }

    internal void SetCell(TargetBodyPart part, Cell? cell)
    {
        if (cell is { } value)
        {
            if (_cells.TryGetValue(part, out var old) && old == value)
                return;

            _cells[part] = value;
        }
        else
        {
            if (!_cells.Remove(part))
                return;

            if (_hover == part)
                _hover = null;
        }

        var area = _hitAreas[part];
        area.Visible = cell != null;
        area.ToolTip = cell?.Tooltip;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var scale = Scale * UIScale;
        var rect = UIBox2.FromDimensions(Vector2.Zero, new Vector2(SpriteSize * scale));
        foreach (var (part, _, _) in Slots)
        {
            if (!_cells.TryGetValue(part, out var cell))
                continue;

            var color = cell.Missing ? Color.White.WithAlpha(0.3f) : Color.White;
            handle.DrawTextureRect(cell.Texture, rect, color);
            if (cell.Bleeding is { } overlay)
                handle.DrawTextureRect(overlay, rect, color);
        }

        if (_hover is { } hovered && hovered != Selected)
            DrawOutline(handle, hovered, rect, hovered: true);
        if (Selected is { } selected)
            DrawOutline(handle, selected, rect, hovered: false);

        foreach (var (part, _, box) in Slots)
        {
            if (!_cells.TryGetValue(part, out var cell) || !cell.Opened)
                continue;

            var origin = new Vector2(box.Right - 1.5f, box.Top - 0.5f) * scale;
            var border = 0.4f * scale;
            handle.DrawRect(UIBox2.FromDimensions(origin, new Vector2(2f * scale)), OpenedBorder);
            handle.DrawRect(UIBox2.FromDimensions(origin + new Vector2(border), new Vector2(2f * scale - border * 2)), Color.FromHex("#E0A93F"));
        }
    }

    private void DrawOutline(DrawingHandleScreen handle, TargetBodyPart part, UIBox2 rect, bool hovered)
    {
        if (!_cells.TryGetValue(part, out var cell))
            return;

        handle.UseShader(GetOutline(cell.Texture, hovered));
        handle.DrawTextureRect(cell.Texture, rect);
        handle.UseShader(null);
        if (cell.Bleeding is { } overlay)
            handle.DrawTextureRect(overlay, rect);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        foreach (var shader in _outlines.Values)
            shader.Dispose();
        _outlines.Clear();
        _hover = null;
    }

    private ShaderInstance GetOutline(Texture texture, bool hovered)
    {
        var frame = new Vector4(0, 0, 1, 1);
        if (texture is AtlasTexture atlas)
        {
            // Match Clyde's bottom-origin UVs. Neighbor samples must not cross RSI frames.
            var bounds = atlas.SubRegion;
            var (width, height) = atlas.SourceTexture.Size;
            frame = new Vector4(bounds.Left / width, (height - bounds.Bottom) / height,
                bounds.Right / width, (height - bounds.Top) / height);
        }

        // Draw commands retain the shader instance, so do not edit an instance shared by other frames.
        var key = (frame, hovered);
        if (_outlines.TryGetValue(key, out var cached))
            return cached;

        var shader = _outlinePrototype.InstanceUnique();
        shader.SetParameter("frame_uv", frame);
        shader.SetParameter("outline_color", hovered ? Accent.WithAlpha(0.5f) : Accent);
        _outlines.Add(key, shader);
        return shader;
    }

    internal readonly record struct Cell(Texture Texture, Texture? Bleeding, bool Opened, bool Missing, string Tooltip);
}
