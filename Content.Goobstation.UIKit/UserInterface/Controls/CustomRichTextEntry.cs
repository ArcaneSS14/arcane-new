// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Text;
using Content.Goobstation.UIKit.UserInterface.RichText;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Collections;
// Arcane-Start
using Robust.Client.Console;
using Robust.Shared.Input;
// Arcane-End

namespace Content.Goobstation.UIKit.UserInterface.Controls;

public struct CustomRichTextEntry
{
    private static readonly Color SelectionColor = new(55, 105, 166, 210); // Arcane

    public static readonly Type[] DefaultTags =
    [
        typeof(BoldItalicTag),
        typeof(BoldTag),
        typeof(BulletTag),
        typeof(ColorTag),
        typeof(HeadingTag),
        typeof(ItalicTag),
        typeof(ButtonTag),
        typeof(IconTag),
        typeof(EntityTextureTag),
        typeof(RadioIconTag),
        typeof(TextureTag),
    ];

    private readonly Color _defaultColor;
    private readonly Type[]? _tagsAllowed;
    private readonly Control _parent;

    private readonly IEntityManager _entManager;
    private int _firstLineExtraHeight; // Arcane

    public readonly FormattedMessage Message;
    // Arcane-Start
    internal Color? CardAccent { get; set; }
    internal string? CardRightBadge { get; set; }
    internal Control? CardPortrait { get; set; }
    internal int CardPortraitIndent;
    internal int CardBadgeWidth;
    internal int CardBadgeRowHeight;
    internal int CardHeaderReservation;
    // Arcane-End

    /// <summary>
    ///     The vertical size of this entry, in pixels.
    /// </summary>
    public int Height;

    /// <summary>
    ///     The horizontal size of this entry, in pixels.
    /// </summary>
    public int Width;

    /// <summary>
    ///     The combined text indices in the message's text tags to put line breaks.
    /// </summary>
    public ValueList<int> LineBreaks;

    public bool IsInBox;
    public float Margin = 64f;
    public float BoxPadding = 8f;

    public readonly Dictionary<int, Control>? Controls;

    public CustomRichTextEntry(
            FormattedMessage message,
            Control parent,
            MarkupTagManager tagMan,
            IEntityManager entMan,
            Color? defaultColor = null)
        : this(message, parent, tagMan, entMan, DefaultTags, defaultColor) {}

    public CustomRichTextEntry(
            FormattedMessage message,
            Control parent,
            MarkupTagManager tagManager,
            IEntityManager entManager,
            Type[]? tagsAllowed,
            Color? defaultColor = null)
    {
        Message = message;
        Height = 0;
        Width = 0;
        LineBreaks = default;
        IsInBox = false;
        _entManager = entManager;
        _defaultColor = defaultColor ?? new(200, 200, 200);
        _tagsAllowed = tagsAllowed;
        _parent = parent;
        Dictionary<int, Control>? tagControls = null;

        var nodeIndex = -1;
        foreach (var node in Message)
        {
            nodeIndex++;

            if (node.Name == null)
                continue;

            if (node.Name == ExamineBorderTag.TagName)
                IsInBox = true;

            // Arcane-Edit-Start: create marked command links directly, without a nested label.
            if (!tagManager.TryGetMarkupTagHandler(node.Name, _tagsAllowed, out var handler))
                continue;

            Control control;
            if (handler is CommandLinkTag &&
                node.Attributes.TryGetValue("square", out var squareParam) &&
                (!squareParam.TryGetLong(out var squareValue) || squareValue != 0) &&
                node.Value.TryGetString(out var label) &&
                node.Attributes.TryGetValue("command", out var commandParam) &&
                commandParam.TryGetString(out var command))
            {
                var tooltip = node.Attributes.TryGetValue("title", out var title) ? title.StringValue : null;
                control = new SquareCommandLink(label, command, tooltip);
            }
            else
            {
                if (!handler.TryCreateControl(node, out var tagControl))
                    continue;

                // Handlers are shared and must return a new control for each entry.
                DebugTools.Assert(handler.TryCreateControl(node, out var other) && other != tagControl);
                control = tagControl;
            }
            // Arcane-Edit-End

            control.ReservesSpace = true; // Arcane
            parent.Children.Add(control);

            tagControls ??= new Dictionary<int, Control>();
            tagControls.Add(nodeIndex, control);
        }

        Controls = tagControls;
    }
    // TODO RICH TEXT
    // Somehow ensure that this **has** to be called when removing rich text from some control.
    /// <summary>
    /// Remove all owned controls from their parents.
    /// </summary>
    public readonly void RemoveControls()
    {
        CardPortrait?.Orphan(); // Arcane
        if (Controls == null)
            return;

        foreach (var ctrl in Controls.Values)
        {
            ctrl.Orphan();
        }
    }

    /// <summary>
    ///     Recalculate line dimensions and where it has line breaks for word wrapping.
    /// </summary>
    /// <param name="defaultFont">The font being used for display.</param>
    /// <param name="maxSizeX">The maximum horizontal size of the container of this entry.</param>
    /// <param name="uiScale"></param>
    /// <param name="lineHeightScale"></param>
    public CustomRichTextEntry Update(MarkupTagManager tagManager, Font defaultFont, float maxSizeX, float uiScale, float lineHeightScale = 1)
    {
        // This method is gonna suck due to complexity.
        // Bear with me here.
        // I am so deeply sorry for the person adding stuff to this in the future.

        Height = defaultFont.GetHeight(uiScale);
        _firstLineExtraHeight = 0; // Arcane
        LineBreaks.Clear();

        if (IsInBox && maxSizeX > 0)
            maxSizeX -= Margin * uiScale;

        int? breakLine;
        var wordWrap = new CustomWordWrap(CardHeaderReservation > 0 ? Math.Max(1f, maxSizeX - CardHeaderReservation) : maxSizeX); // Arcane-Edit: new CustomWordWrap(maxSizeX) > new CustomWordWrap(CardHeaderReservation > 0 ? Math.Max(1f, maxSizeX - CardHeaderReservation) : maxSizeX)
        var headerReserved = CardHeaderReservation > 0; // Arcane
        var context = new MarkupDrawingContext(_parent);
        context.Font.Push(defaultFont);
        context.Color.Push(_defaultColor);

        // Go over every node.
        // Nodes can change the markup drawing context and return additional text.
        // It's also possible for nodes to return inline controls. They get treated as one large rune.
        var nodeIndex = -1;
        foreach (var node in Message)
        {
            nodeIndex++;
            var text = ProcessNode(tagManager, node, context);

            if (!context.Font.TryPeek(out var font))
                font = defaultFont;

            // And go over every character.
            foreach (var rune in text.EnumerateRunes())
            {
                if (ProcessRune(ref this, rune, out breakLine))
                    continue;

                // Uh just skip unknown characters I guess.
                if (!font.TryGetCharMetrics(rune, uiScale, out var metrics))
                    continue;

                if (ProcessMetric(ref this, metrics, out breakLine))
                    return this;
            }

            if (Controls == null || !Controls.TryGetValue(nodeIndex, out var control))
                continue;

            control.Measure(new Vector2(Math.Max(0, maxSizeX) / uiScale, float.PositiveInfinity)); // Arcane-Edit: pixel width > virtual width

            var desiredSize = control.DesiredPixelSize;
            // Arcane-Start: reserve the height of the follow square above the next line.
            if (control is SquareCommandLink && LineBreaks.Count == 0)
            {
                var extraHeight = Math.Max(_firstLineExtraHeight, desiredSize.Y - defaultFont.GetHeight(uiScale));
                Height += extraHeight - _firstLineExtraHeight;
                _firstLineExtraHeight = extraHeight;
            }
            // Arcane-End
            var controlMetrics = new CharMetrics(
                0, 0,
                desiredSize.X,
                desiredSize.X,
                desiredSize.Y);

            if (ProcessMetric(ref this, controlMetrics, out breakLine))
                return this;
        }

        Width = wordWrap.FinalizeText(out breakLine);
        CheckLineBreak(ref this, breakLine);

        return this;

        bool ProcessRune(ref CustomRichTextEntry src, Rune rune, out int? outBreakLine)
        {
            wordWrap.NextRune(rune, out breakLine, out var breakNewLine, out var skip);
            CheckLineBreak(ref src, breakLine);
            CheckLineBreak(ref src, breakNewLine);
            // Arcane-Start: card body returns to the full width after the heading.
            if (headerReserved && breakNewLine != null)
            {
                wordWrap.SetMaxWidth(maxSizeX);
                headerReserved = false;
            }
            // Arcane-End
            outBreakLine = breakLine;
            return skip;
        }

        bool ProcessMetric(ref CustomRichTextEntry src, CharMetrics metrics, out int? outBreakLine)
        {
            wordWrap.NextMetrics(metrics, out breakLine, out var abort);
            CheckLineBreak(ref src, breakLine);
            outBreakLine = breakLine;
            return abort;
        }

        void CheckLineBreak(ref CustomRichTextEntry src, int? line)
        {
            if (line is { } l)
            {
                src.LineBreaks.Add(l);
                if (!context.Font.TryPeek(out var font))
                    font = defaultFont;

                src.Height += GetLineHeight(font, uiScale, lineHeightScale);
            }
        }
    }

    internal readonly void HideControls()
    {
        // Arcane-Start
        if (CardPortrait != null)
            CardPortrait.Visible = false;
        // Arcane-End
        if (Controls == null)
            return;

        foreach (var control in Controls.Values)
        {
            control.Visible = false;
        }
    }

    public readonly void Draw(
        MarkupTagManager tagManager,
        DrawingHandleBase handle,
        Font defaultFont,
        UIBox2 drawBox,
        float verticalOffset,
        Vector2i scrollBarPixelSize,
        MarkupDrawingContext context,
        float uiScale,
        // Arcane-Edit-Start
        float lineHeightScale = 1,
        System.Range? selection = null)
        // Arcane-Edit-End
    {
        // Draw background box
        if (IsInBox)
        {
            // Arcane-Edit-Start: measure the decorated box before the pass that paints the selection.
            var screenHandle = (DrawingHandleScreen) handle;
            var bounds = DrawBoxContent(tagManager, handle, defaultFont, drawBox, verticalOffset,
                scrollBarPixelSize, context, uiScale, lineHeightScale);
            // Arcane-Edit-End

            screenHandle.DrawRect(
                bounds,
                Color.FromHex("#1b1a22"),
                true);

            screenHandle.DrawRect(
                bounds,
                Color.FromHex("#282D31"),
                false
            );
        }

        // And draw actual content
        // Arcane-Edit-Start
        DrawBoxContent(tagManager, handle, defaultFont, drawBox, verticalOffset, scrollBarPixelSize, context,
            uiScale, lineHeightScale, selection);
        // Arcane-Edit-End
    }

    private readonly UIBox2 DrawBoxContent(
        MarkupTagManager tagManager,
        DrawingHandleBase handle,
        Font defaultFont,
        UIBox2 drawBox,
        float verticalOffset,
        Vector2i scrollBarPixelSize,
        MarkupDrawingContext context,
        float uiScale,
        // Arcane-Edit-Start
        float lineHeightScale,
        System.Range? selection = null)
        // Arcane-Edit-End
    {
        context.Clear();
        context.Color.Push(_defaultColor);
        context.Font.Push(defaultFont);

        float sPixelWidth = 0f;
        float margin = 0f;
        if (IsInBox)
        {
            sPixelWidth = scrollBarPixelSize.X;
            margin = (Margin / 4) * uiScale;
        }

        var globalBreakCounter = 0;
        var lineBreakIndex = 0;
        // Arcane-Edit-Start
        var ascent = defaultFont.GetAscent(uiScale);
        var defaultLineHeight = GetLineHeight(defaultFont, uiScale, lineHeightScale);
        var baseLine = drawBox.TopLeft + new Vector2(margin - sPixelWidth, ascent + verticalOffset);
        var selectionTop = baseLine.Y - ascent;
        var selectionLineHeight = defaultLineHeight + _firstLineExtraHeight;
        var selectedFrom = selection?.Start.Value ?? 0;
        var selectedTo = selection?.End.Value ?? 0;
        // Arcane-Edit-End
        var baseLineBase = baseLine;

        var screenHandle = (DrawingHandleScreen) handle;

        var nodeIndex = -1;
        foreach (var node in Message)
        {
            nodeIndex++;
            var text = ProcessNode(tagManager, node, context);
            if (!context.Color.TryPeek(out var color) || !context.Font.TryPeek(out var font))
            {
                color = _defaultColor;
                font = defaultFont;
            }

            foreach (var rune in text.EnumerateRunes())
            {
                if (lineBreakIndex < LineBreaks.Count &&
                    LineBreaks[lineBreakIndex] == globalBreakCounter)
                {
                    // Arcane-Edit-Start
                    var lineHeight = GetWrappedLineHeight(font, uiScale, lineHeightScale, lineBreakIndex);
                    baseLine = new Vector2(drawBox.Left + margin - sPixelWidth, baseLine.Y + lineHeight);
                    selectionTop = baseLine.Y - ascent;
                    selectionLineHeight = defaultLineHeight;
                    // Arcane-Edit-End
                    lineBreakIndex += 1;
                }

                // Arcane-Start
                if (globalBreakCounter < selectedTo && globalBreakCounter >= selectedFrom &&
                    rune.Value != '\n' && font.TryGetCharMetrics(rune, uiScale, out var metrics))
                {
                    screenHandle.DrawRect(UIBox2.FromDimensions(baseLine.X, selectionTop, metrics.Advance, selectionLineHeight), SelectionColor);
                }
                // Arcane-End
                var advance = font.DrawChar(handle, rune, baseLine, uiScale, color);
                baseLine.X += advance;

                globalBreakCounter += rune.Utf16SequenceLength; // Arcane-Edit: one per rune > UTF-16 length, as in CustomWordWrap
            }

            if (Controls == null || !Controls.TryGetValue(nodeIndex, out var control))
                continue;

            // Controls may have been previously hidden via HideControls due to being "out-of frame".
            // If this ever gets replaced with RectClipContents / scissor box testing, this can be removed.
            control.Visible = true;

            var invertedScale = 1f / uiScale;
            var pos = new Vector2(baseLine.X * invertedScale, (baseLine.Y - defaultFont.GetAscent(uiScale)) * invertedScale);
            // Arcane-Edit-Start: re-measure if invalidated by UI scale changes and arrange to measured bounds.
            if (!control.IsMeasureValid)
                control.Measure(new Vector2(Math.Max(0, drawBox.Width) / uiScale, float.PositiveInfinity));
            control.Arrange(UIBox2.FromDimensions(pos, control.DesiredSize));
            // Arcane-Edit-End
            if (control is StaticSpriteView staticSprite &&
                staticSprite.Entity is not null &&
                _entManager.TryGetComponent<MetaDataComponent>(staticSprite.Entity, out var metaData) &&
                _entManager.TryGetComponent<SpriteComponent>(staticSprite.Entity, out var spriteComp) &&
                !metaData.Deleted)
            {
                var spritePos = new Vector2(
                        pos.X + (staticSprite.SetWidth/2),
                        pos.Y + (staticSprite.SetHeight/2));
                float spriteScaleX;
                float spriteScaleY;
                if (spriteComp.Icon is not null)
                {
                    spriteScaleX = staticSprite.SetWidth / spriteComp.Icon.Default.Size.X;
                    spriteScaleY = staticSprite.SetHeight / spriteComp.Icon.Default.Size.Y;
                }
                else
                {
                    spriteScaleX = 1f;
                    spriteScaleY = 1f;
                }

                screenHandle.DrawEntity(staticSprite.Entity.Value,
                        spritePos * uiScale,
                        new Vector2(spriteScaleX, spriteScaleY) * uiScale,
                        Angle.Zero);
            }

            var advanceX = control.DesiredPixelSize.X; // Arcane-Edit: virtual width with margin > measured pixel width
            baseLine.X += advanceX;
        }

        var boxPadding = (BoxPadding * uiScale);

        var topLeft = new Vector2(drawBox.Left + (margin - boxPadding) - sPixelWidth, baseLineBase.Y - boxPadding);
        var bottomRight = new Vector2(drawBox.Right - (margin - boxPadding) - sPixelWidth, baseLine.Y - defaultLineHeight + boxPadding); // Arcane-Edit: reuse line height
        if (topLeft.X > bottomRight.X)
            topLeft.X = bottomRight.X;
        if (topLeft.Y > bottomRight.Y)
            topLeft.Y = bottomRight.Y;

        return new UIBox2(topLeft, bottomRight);
    }

    private readonly string ProcessNode(MarkupTagManager tagManager, MarkupNode node, MarkupDrawingContext context)
    {
        // If a nodes name is null it's a text node.
        if (node.Name == null)
            return node.Value.StringValue ?? "";

        //Skip the node if there is no markup tag for it.
        if (!tagManager.TryGetMarkupTagHandler(node.Name, _tagsAllowed, out var tag))
            return "";

        if (!node.Closing)
        {
            tag.PushDrawContext(node, context);
            return tag.TextBefore(node);
        }

        try
        {
            tag.PopDrawContext(node, context);
        }
        catch
        {
            throw new Exception($"Bad closing tag for {node.Name}");
        }
        return tag.TextAfter(node);
    }

    private static int GetLineHeight(Font font, float uiScale, float lineHeightScale)
    {
        var height = font.GetLineHeight(uiScale);
        return (int)(height * lineHeightScale);
    }

    // Arcane-Start
    private readonly int GetWrappedLineHeight(Font font, float scale, float lineHeightScale, int lineBreakIndex)
        => GetLineHeight(font, scale, lineHeightScale) + (lineBreakIndex == 0 ? _firstLineExtraHeight : 0);

    internal readonly int? FindTextOffset(
        MarkupTagManager tagManager,
        Font defaultFont,
        UIBox2 contentBox,
        float verticalOffset,
        int scrollBarWidth,
        float scale,
        Vector2 position,
        ref float bestVerticalDistance,
        ref float bestHorizontalDistance)
    {
        (contentBox, verticalOffset) = CustomOutputPanel.ResolveEntryTextLayout(contentBox, verticalOffset, this, scale);
        var context = new MarkupDrawingContext(_parent);
        context.Font.Push(defaultFont);
        context.Color.Push(_defaultColor);

        var left = contentBox.Left + (IsInBox ? Margin / 4 * scale - scrollBarWidth : 0);
        var top = contentBox.Top + verticalOffset;
        var lineHeight = defaultFont.GetLineHeight(scale);
        var height = lineHeight + _firstLineExtraHeight;
        var x = left;
        var offset = 0;
        var lineBreakIndex = 0;
        var nodeIndex = -1;
        int? bestOffset = null;

        foreach (var node in Message)
        {
            nodeIndex++;
            var text = ProcessNode(tagManager, node, context);
            if (!context.Font.TryPeek(out var font))
                font = defaultFont;

            foreach (var rune in text.EnumerateRunes())
            {
                if (lineBreakIndex < LineBreaks.Count && LineBreaks[lineBreakIndex] == offset)
                {
                    top += GetWrappedLineHeight(font, scale, 1, lineBreakIndex++);
                    height = lineHeight;
                    x = left;
                }

                if (top >= contentBox.Bottom || top - position.Y > bestVerticalDistance)
                    return bestOffset;

                var start = offset;
                offset += rune.Utf16SequenceLength;
                var bottom = top + height;
                var verticalDistance = Math.Max(0, Math.Max(top - position.Y, position.Y - bottom));
                if (bottom <= contentBox.Top || verticalDistance > bestVerticalDistance ||
                    !font.TryGetCharMetrics(rune, scale, out var metrics))
                {
                    continue;
                }

                var right = x + metrics.Advance;
                var after = position.X >= (x + right) / 2;
                var horizontalDistance = Math.Abs(position.X - (after ? right : x));
                x = right;
                if (metrics.Advance <= 0 || rune.Value == '\n' ||
                    (verticalDistance == bestVerticalDistance && horizontalDistance >= bestHorizontalDistance))
                {
                    continue;
                }

                bestVerticalDistance = verticalDistance;
                bestHorizontalDistance = horizontalDistance;
                bestOffset = after ? offset : start;
            }

            if (Controls != null && Controls.TryGetValue(nodeIndex, out var control))
                x += control.DesiredPixelSize.X;
        }

        return bestOffset;
    }

    internal readonly string GetSelectableText(MarkupTagManager tagManager)
    {
        var text = new StringBuilder();
        foreach (var node in Message)
        {
            if (node.Name == null)
                text.Append(node.Value.StringValue);
            else if (tagManager.TryGetMarkupTagHandler(node.Name, _tagsAllowed, out var tag))
                text.Append(node.Closing ? tag.TextAfter(node) : tag.TextBefore(node));
        }

        return text.ToString();
    }

    private sealed partial class SquareCommandLink : Label
    {
        private readonly string _command;
        private bool _pressed;

        public SquareCommandLink(string text, string command, string? tooltip)
        {
            _command = command;
            Text = text;
            VerticalAlignment = VAlignment.Stretch;
            Align = AlignMode.Center;
            VAlign = VAlignMode.Center;
            MouseFilter = MouseFilterMode.Stop;
            FontColorOverride = Color.LightBlue;
            DefaultCursorShape = CursorShape.Hand;
            ToolTip = tooltip;
            RectClipContent = true;
            OnMouseEntered += _ => FontColorOverride = Color.Blue;
            OnMouseExited += _ => FontColorOverride = Color.LightBlue;
        }

        protected override void KeyBindDown(GUIBoundKeyEventArgs args)
        {
            base.KeyBindDown(args);
            if (args.Function == EngineKeyFunctions.UIClick)
                _pressed = HasPoint(args.RelativePixelPosition / UIScale);
        }

        protected override void KeyBindUp(GUIBoundKeyEventArgs args)
        {
            base.KeyBindUp(args);
            if (args.Function != EngineKeyFunctions.UIClick || !_pressed)
                return;

            _pressed = false;
            if (HasPoint(args.RelativePixelPosition / UIScale))
                IoCManager.Resolve<IClientConsoleHost>().ExecuteCommand(_command);
        }

        protected override void ControlFocusExited()
        {
            base.ControlFocusExited();
            _pressed = false;
        }

        protected override bool HasPoint(Vector2 point)
            => point.X >= 0 && point.X < Size.X && point.Y >= 0 && point.Y < Size.Y;

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            var size = base.MeasureOverride(availableSize);
            return new Vector2(Math.Max(size.X, size.Y));
        }
    }
    // Arcane-End
}
