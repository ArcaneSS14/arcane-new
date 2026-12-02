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
    private static readonly ProtoId<ShaderPrototype> OutlineShader = "SelectionOutline";
    private static readonly Color Accent = SurgeryChartWindow.ChartAccent;
    private static readonly Color OpenedBorder = Color.FromHex("#1B1B1E");

    private readonly ShaderInstance _selectedOutline;
    private readonly ShaderInstance _hoverOutline;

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
        var proto = IoCManager.Resolve<IPrototypeManager>();
        _selectedOutline = CreateOutline(proto, Accent);
        _hoverOutline = CreateOutline(proto, Accent.WithAlpha(0.5f));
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
            DrawOutline(handle, hovered, rect, _hoverOutline);
        if (Selected is { } selected)
            DrawOutline(handle, selected, rect, _selectedOutline);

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

    private void DrawOutline(DrawingHandleScreen handle, TargetBodyPart part, UIBox2 rect, ShaderInstance outline)
    {
        if (!_cells.TryGetValue(part, out var cell))
            return;

        handle.UseShader(outline);
        handle.DrawTextureRect(cell.Texture, rect);
        handle.UseShader(null);
        if (cell.Bleeding is { } overlay)
            handle.DrawTextureRect(overlay, rect);
    }

    private static ShaderInstance CreateOutline(IPrototypeManager proto, Color color)
    {
        var shader = proto.Index(OutlineShader).InstanceUnique();
        shader.SetParameter("outline_width", 0.5f);
        shader.SetParameter("outline_fullbright", true);
        shader.SetParameter("outline_color", color);
        return shader;
    }

    internal readonly record struct Cell(Texture Texture, Texture? Bleeding, bool Opened, bool Missing, string Tooltip);
}
