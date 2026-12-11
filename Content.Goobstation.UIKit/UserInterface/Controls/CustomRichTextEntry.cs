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
    // Arcane-Start
    private int _firstLineExtraHeight;
    internal uint SelectionLayoutRevision { get; private set; }
    private FormattedMessage? _repeatBaseMessage;
    private bool _repeatSuffixNeedsControlRebuild;
    // Arcane-End

    public FormattedMessage Message { readonly get; private set; } // Arcane-Edit: readonly field > read-only public property
    // Arcane-Start
    internal Color? CardAccent { get; set; }
    internal string? CardRightBadge { get; set; }
    internal Control? CardPortrait { get; set; }
    internal Texture? CardIcon { get; set; }
    internal bool CardEmphasizePortrait { get; set; }
    internal bool CardUrgent { get; set; }
    internal bool CardFrameIcon { get; set; }
    internal bool CardAllowBoth { get; set; }
    internal int CardMediaSize;
    internal int CardInlineIconSize;
    internal int CardHeadingIndent;
    internal int CardBodyIndent;
    internal int CardHeadingTop;
    internal int CardBandHeight;
    internal readonly float CardHeadingTopExact => (CardBandHeight - CardHeaderHeight - CardBadgeRowHeight) / 2f;
    internal int CardPortraitTop;
    internal int CardHeaderHeight;
    internal int CardHeadingWidth;
    internal int CardBadgeInkAbove;
    internal int CardBadgeInkBelow;
    internal bool CardSingleLineHeading;
    internal float CardMarqueeWidth;
    internal float CardMarqueeOffset;
    internal float CardMarqueeTime;
    internal TimeSpan? CardMarqueeLastFrame;
    private int _cardHeadingLineHeight;
    private int _cardHeadingCapAbove;
    private int _cardHeadingCapBelow;
    private int _cardBodyBreakIndex;
    private int _cardBodyGap;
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

            // Arcane-Edit-Start: Create marked command links directly, without a nested label.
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

    // Arcane-Start
    internal void SetRepeatSuffix(FormattedMessage suffix, MarkupTagManager tagManager)
    {
        var baseMessage = _repeatBaseMessage ?? Message;
        var updatedMessage = new FormattedMessage(baseMessage.Count + suffix.Count);
        updatedMessage.AddMessage(baseMessage);
        updatedMessage.AddMessage(suffix);

        // The localized counter normally uses only these built-in formatting handlers.
        var needsControlRebuild = false;
        foreach (var node in suffix)
        {
            if (node.Name is not { } name)
                continue;

            if (!tagManager.TryGetMarkupTagHandler(name, _tagsAllowed, out var handler)
                || handler is not (FontTag or ColorTag or BoldTag))
            {
                needsControlRebuild = true;
                break;
            }
        }

        if (needsControlRebuild || _repeatSuffixNeedsControlRebuild)
        {
            RemoveControls();
            this = new CustomRichTextEntry(updatedMessage, _parent, tagManager, _entManager, _tagsAllowed, _defaultColor);
        }
        else
        {
            // The body node indices are unchanged, so their controls can stay attached.
            Message = updatedMessage;
        }

        _repeatBaseMessage = baseMessage;
        _repeatSuffixNeedsControlRebuild = needsControlRebuild;
    }
    // Arcane-End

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
        // Arcane-Start
        _firstLineExtraHeight = 0;
        _cardBodyBreakIndex = -1;
        _cardBodyGap = 0;
        CardHeaderHeight = CardHeadingWidth = 0;
        _cardHeadingLineHeight = _cardHeadingCapAbove = _cardHeadingCapBelow = 0;
        SelectionLayoutRevision++;
        // Arcane-End
        LineBreaks.Clear();

        if (IsInBox && maxSizeX > 0)
            maxSizeX -= Margin * uiScale;

        int? breakLine;
        // Arcane-Edit-Start: reserve heading media and the badge only for announcement cards.
        var wordWrap = new CustomWordWrap(CardAccent == null
            ? maxSizeX
            : CardSingleLineHeading ? float.PositiveInfinity
            : Math.Max(1f, maxSizeX - CardHeadingIndent - CardHeaderReservation));
        // Arcane-Edit-End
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
                if (GetDrawnCharMetrics(font, rune, uiScale) is not { } metrics) // Arcane-Edit: Measure the advance used by DrawChar.
                    continue;

                // Arcane-Start: center the cap line; descenders and accents must not move the heading baseline.
                if (CardAccent != null && _cardBodyBreakIndex < 0 && _cardHeadingCapAbove == 0 && metrics.Height > 0)
                {
                    var cap = GetDrawnCharMetrics(font, new Rune('H'), uiScale) ?? metrics;
                    _cardHeadingCapAbove = cap.BearingY;
                    _cardHeadingCapBelow = cap.Height - cap.BearingY;
                }
                // Arcane-End
                if (ProcessMetric(ref this, metrics, out breakLine))
                    return this;
            }

            if (Controls == null || !Controls.TryGetValue(nodeIndex, out var control))
                continue;

            control.Measure(new Vector2(Math.Max(0, maxSizeX) / uiScale, float.PositiveInfinity)); // Arcane-Edit: pixel width > virtual width

            var desiredSize = control.DesiredPixelSize;
            // Arcane-Start: Reserve the height of the follow square above the next line.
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
            var previousWidth = wordWrap.PosX; // Arcane
            wordWrap.NextRune(rune, out breakLine, out var breakNewLine, out var skip);
            CheckLineBreak(ref src, breakLine);
            CheckLineBreak(ref src, breakNewLine);
            // Arcane-Start: Record the wrapped heading boundary for both the strip and text geometry.
            if (src.CardAccent != null && src._cardBodyBreakIndex < 0 && breakNewLine != null)
            {
                src._cardBodyBreakIndex = src.LineBreaks.Count - 1;
                src.CardHeaderHeight = src.Height - defaultFont.GetHeight(uiScale);
                src.CardHeadingWidth = previousWidth;
                wordWrap.SetMaxWidth(Math.Max(1f, maxSizeX - src.CardBodyIndent));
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

                // Arcane-Edit-Start: share measured heading metrics with rendering.
                var lineHeight = GetLineHeight(font, uiScale, lineHeightScale);
                if (src.CardAccent != null && src.LineBreaks.Count == 1)
                    src._cardHeadingLineHeight = lineHeight;
                src.Height += lineHeight;
                // Arcane-Edit-End
            }
        }
    }

    // Arcane-Start
    internal void SetCardBodyGap(int gap)
    {
        if (_cardBodyBreakIndex >= 0)
            _cardBodyGap = gap;
    }

    private readonly int GetWrappedLineIndent(int breakIndex) =>
        _cardBodyBreakIndex >= 0 && breakIndex >= _cardBodyBreakIndex ? CardBodyIndent : CardHeadingIndent;
    // Arcane-End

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
        IReadOnlyList<UIBox2>? selection = null)
        // Arcane-Edit-End
    {
        /* // Arcane-Edit-Start: Measure box content only when IsInBox is true.
        var screenHandle = (DrawingHandleScreen) handle;
        // TODO: It should precalculate, instead of drawing, calculate and draw again
        var bounds = DrawBoxContent(
                tagManager,
                handle,
                defaultFont,
                drawBox,
                verticalOffset,
                scrollBarPixelSize,
                context,
                uiScale,
                lineHeightScale);
        */ // Arcane-Edit-End

        // Draw background box
        if (IsInBox)
        {
            // Arcane-Edit-Start: Measure the decorated box before the pass that paints the selection.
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

        // Arcane-Start: Spans are prepared by the panel when input, scroll, or layout changes.
        if (selection is { Count: > 0 })
        {
            DrawSelection((DrawingHandleScreen) handle, selection, drawBox,
                GetSelectionOrigin(drawBox, verticalOffset, scrollBarPixelSize.X, uiScale));
        }
        // Arcane-End

        // And draw actual content
        DrawBoxContent(tagManager, handle, defaultFont, drawBox, verticalOffset, scrollBarPixelSize, context, uiScale, lineHeightScale);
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
        float lineHeightScale = 1)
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
        // Arcane-Edit-Start: align the heading with its icon, independently of the portrait.
        var baseLine = drawBox.TopLeft + new Vector2(margin - sPixelWidth + CardHeadingIndent,
            defaultFont.GetAscent(uiScale) + verticalOffset);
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
                    // Arcane-Edit-Start: share the per-line card offset with hit testing.
                    baseLine = new Vector2(drawBox.Left + margin - sPixelWidth + GetWrappedLineIndent(lineBreakIndex),
                        baseLine.Y + GetWrappedLineHeight(font, uiScale, lineHeightScale, lineBreakIndex));
                    // Arcane-Edit-End
                    lineBreakIndex += 1;
                }

                // Arcane-Edit-Start: align card titles to the cap line and draw overflow inside the heading area.
                if (CardAccent != null && _cardBodyBreakIndex >= lineBreakIndex)
                {
                    var baseline = baseLine;
                    var rowCenter = baseline.Y - defaultFont.GetAscent(uiScale)
                        + _cardHeadingLineHeight / 2f + CardHeadingTopExact - CardHeadingTop;
                    baseline.Y = AnnouncementCardStyle.CenterInk(rowCenter, _cardHeadingCapAbove, _cardHeadingCapBelow);
                    baseLine.X += CardMarqueeWidth > 0f
                        ? DrawMarqueeGlyph(handle, font, rune, baseline, uiScale, color, drawBox.Left + CardHeadingIndent)
                        : font.DrawChar(handle, rune, baseline, uiScale, color);
                }
                else
                {
                    baseLine.X += font.DrawChar(handle, rune, baseLine, uiScale, color);
                }
                // Arcane-Edit-End

                globalBreakCounter += rune.Utf16SequenceLength; // Arcane-Edit: one per rune > UTF-16 length, as in CustomWordWrap
            }

            if (Controls == null || !Controls.TryGetValue(nodeIndex, out var control))
                continue;

            // Controls may have been previously hidden via HideControls due to being "out-of frame".
            // If this ever gets replaced with RectClipContents / scissor box testing, this can be removed.
            control.Visible = true;

            var invertedScale = 1f / uiScale;
            var pos = new Vector2(baseLine.X * invertedScale, (baseLine.Y - defaultFont.GetAscent(uiScale)) * invertedScale);
            // Arcane-Edit-Start: Re-measure if invalidated by UI scale changes and arrange to measured bounds.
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
        var bottomRight = new Vector2(drawBox.Right - (margin - boxPadding) - sPixelWidth, baseLine.Y - GetLineHeight(defaultFont, uiScale, lineHeightScale) + boxPadding);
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
    {
        var lineHeight = _cardBodyBreakIndex >= lineBreakIndex && _cardHeadingLineHeight > 0
            ? _cardHeadingLineHeight
            : GetLineHeight(font, scale, lineHeightScale);
        return lineHeight + (lineBreakIndex == 0 ? _firstLineExtraHeight : 0)
            + (lineBreakIndex == _cardBodyBreakIndex ? _cardBodyGap : 0);
    }

    private readonly float DrawMarqueeGlyph(DrawingHandleBase handle, Font font, Rune rune, Vector2 baseline,
        float scale, Color color, float clipLeft)
    {
        if (GetDrawnCharMetrics(font, rune, scale) is not { } metrics)
            return 0f;

        baseline.X -= CardMarqueeOffset;
        var inkLeft = baseline.X + metrics.BearingX;
        var inkRight = inkLeft + metrics.Width;
        var clipRight = clipLeft + CardMarqueeWidth;
        if (inkLeft >= clipLeft && inkRight <= clipRight)
        {
            // Fade glyphs before they leave the slot; each glyph is clipped against the badge and icon.
            var fade = 8f * scale;
            var leftFade = CardMarqueeOffset > 0f ? Math.Clamp((inkLeft - clipLeft) / fade, 0f, 1f) : 1f;
            var rightFade = CardMarqueeOffset < CardHeadingWidth - CardMarqueeWidth
                ? Math.Clamp((clipRight - inkRight) / fade, 0f, 1f)
                : 1f;
            font.DrawChar(handle, rune, baseline, scale, color.WithAlpha(color.A * Math.Min(leftFade, rightFade)));
        }

        return metrics.Advance;
    }

    internal readonly Vector2 GetSelectionOrigin(UIBox2 box, float verticalOffset, int scrollBarWidth, float scale)
        => new(box.Left + (IsInBox ? Margin / 4 * scale - scrollBarWidth : 0), box.Top + verticalOffset);

    private readonly void DrawSelection(DrawingHandleScreen handle, IReadOnlyList<UIBox2> spans, UIBox2 box,
        Vector2 origin)
    {
        for (var index = 0; index < spans.Count; index++)
        {
            var span = spans[index];
            var heading = CardMarqueeWidth > 0f && span.Top < CardHeaderHeight;
            var shift = heading ? CardMarqueeOffset : 0f;
            var slotLeft = heading ? origin.X + CardHeadingIndent : box.Left;
            var slotRight = heading ? slotLeft + CardMarqueeWidth : box.Right;
            var left = Math.Max(slotLeft, origin.X + span.Left - shift);
            var top = Math.Max(box.Top, origin.Y + span.Top);
            var right = Math.Min(slotRight, origin.X + span.Right - shift);
            var bottom = Math.Min(box.Bottom, origin.Y + span.Bottom);
            if (left < right && top < bottom)
                handle.DrawRect(new UIBox2(left, top, right, bottom), SelectionColor);
        }
    }

    // Keep wrapping and selection aligned with StackedFont.DrawChar. Unlike GetCharMetrics,
    // it keeps looking after a glyph that draws with zero advance.
    private static CharMetrics? GetDrawnCharMetrics(Font font, Rune rune, float scale, bool fallback = true)
    {
        if (font is not StackedFont stacked)
            return font.GetCharMetrics(rune, scale, fallback);

        foreach (var face in stacked.Stack)
        {
            if (GetDrawnCharMetrics(face, rune, scale, fallback: false) is { Advance: not 0 } metrics)
                return metrics;
        }

        return fallback ? GetDrawnCharMetrics(stacked._main, rune, scale) : null;
    }

    private readonly record struct SelectionGlyph(int Start, int End, int Left, int Right);
    private readonly record struct SelectionRow(int First, int End, int Top, int Height);

    internal readonly record struct InlineControlWidth(Control Control, int Width)
    {
        internal static bool Matches(InlineControlWidth[] widths)
        {
            foreach (var width in widths)
            {
                if (width.Control.DesiredPixelSize.X != width.Width)
                    return false;
            }

            return true;
        }
    }

    internal sealed class SelectionLayout
    {
        private readonly SelectionGlyph[] _glyphs;
        private readonly SelectionRow[] _rows;
        private readonly float _marqueeWidth;
        private readonly int _headingIndent;
        private readonly List<UIBox2> _highlights = new();
        private int _highlightStart = -1;
        private int _highlightEnd = -1;

        internal InlineControlWidth[] ControlWidths { get; }
        internal int GeometrySize => _glyphs.Length + _rows.Length + ControlWidths.Length;

        internal SelectionLayout(in CustomRichTextEntry entry, MarkupTagManager tagManager, Font defaultFont,
            float scale)
        {
            _marqueeWidth = entry.CardMarqueeWidth;
            _headingIndent = entry.CardHeadingIndent;
            var glyphs = new List<SelectionGlyph>();
            var rows = new List<SelectionRow>(entry.LineBreaks.Count + 1);
            var controlWidths = entry.Controls is { Count: > 0 } controls
                ? new List<InlineControlWidth>(controls.Count)
                : null;
            var context = new MarkupDrawingContext(entry._parent);
            context.Font.Push(defaultFont);
            context.Color.Push(entry._defaultColor);

            // Replay the finalized layout once on demand. Do not measure the inline controls again.
            var defaultHeight = defaultFont.GetLineHeight(scale);
            var rowFirst = 0;
            var rowX = entry.CardHeadingIndent;
            var rowTop = 0;
            var rowHeight = (entry._cardHeadingLineHeight > 0 ? entry._cardHeadingLineHeight : defaultHeight)
                + entry._firstLineExtraHeight;
            var offset = 0;
            var breakIndex = 0;
            var nodeIndex = -1;
            foreach (var node in entry.Message)
            {
                nodeIndex++;
                var text = entry.ProcessNode(tagManager, node, context);
                if (!context.Color.TryPeek(out _) || !context.Font.TryPeek(out var font))
                    font = defaultFont;

                foreach (var rune in text.EnumerateRunes())
                {
                    if (breakIndex < entry.LineBreaks.Count && entry.LineBreaks[breakIndex] == offset)
                    {
                        if (rowFirst < glyphs.Count)
                            rows.Add(new SelectionRow(rowFirst, glyphs.Count, rowTop, rowHeight));

                        rowFirst = glyphs.Count;
                        rowX = entry.GetWrappedLineIndent(breakIndex);
                        rowTop += entry.GetWrappedLineHeight(font, scale, 1, breakIndex);
                        rowHeight = breakIndex < entry._cardBodyBreakIndex && entry._cardHeadingLineHeight > 0
                            ? entry._cardHeadingLineHeight
                            : defaultHeight;
                        breakIndex++;
                    }

                    var start = offset;
                    offset += rune.Utf16SequenceLength;
                    if (rune.Value == '\n' || GetDrawnCharMetrics(font, rune, scale) is not { } metrics)
                        continue;

                    var right = rowX + metrics.Advance;
                    if (metrics.Advance > 0)
                        glyphs.Add(new SelectionGlyph(start, offset, rowX, right));
                    rowX = right;
                }

                if (controlWidths != null && entry.Controls!.TryGetValue(nodeIndex, out var control))
                {
                    var width = control.DesiredPixelSize.X;
                    controlWidths.Add(new InlineControlWidth(control, width));
                    rowX += width;
                }
            }

            if (rowFirst < glyphs.Count)
                rows.Add(new SelectionRow(rowFirst, glyphs.Count, rowTop, rowHeight));

            _glyphs = glyphs.ToArray();
            _rows = rows.ToArray();
            ControlWidths = controlWidths?.ToArray() ?? [];
        }

        /// <summary>
        /// Finds the text offset nearest the pointer, using the best distance already found in other entries.
        /// </summary>
        public int? FindOffset(Vector2 origin, UIBox2 box, Vector2 position, float marqueeOffset,
            ref float bestVerticalDistance, ref float bestHorizontalDistance)
        {
            var x = position.X - origin.X;
            int? bestOffset = null;
            foreach (var row in _rows)
            {
                var top = origin.Y + row.Top;
                if (top >= box.Bottom || top - position.Y > bestVerticalDistance)
                    break;

                var bottom = top + row.Height;
                var verticalDistance = Math.Max(0, Math.Max(top - position.Y, position.Y - bottom));
                if (bottom <= box.Top || verticalDistance > bestVerticalDistance)
                    continue;

                var heading = _marqueeWidth > 0f && row.Top == 0;
                var slotRight = _headingIndent + _marqueeWidth;
                if (heading && (x <= _headingIndent || x >= slotRight))
                {
                    // Dragging past the marquee selects through the hidden prefix or suffix.
                    var left = x <= _headingIndent;
                    var edgeDistance = Math.Abs(x - (left ? _headingIndent : slotRight));
                    if (verticalDistance == bestVerticalDistance && edgeDistance >= bestHorizontalDistance)
                        continue;

                    bestVerticalDistance = verticalDistance;
                    bestHorizontalDistance = edgeDistance;
                    bestOffset = left ? _glyphs[row.First].Start : _glyphs[row.End - 1].End;
                    continue;
                }

                var rowX = heading ? x + marqueeOffset : x;
                for (var index = row.First; index < row.End; index++)
                {
                    var glyph = _glyphs[index];
                    if (heading && (glyph.Right <= _headingIndent + marqueeOffset ||
                                    glyph.Left >= _headingIndent + marqueeOffset + _marqueeWidth))
                        continue;

                    var after = rowX >= (glyph.Left + glyph.Right) / 2f;
                    var horizontalDistance = Math.Abs(rowX - (after ? glyph.Right : glyph.Left));
                    if (verticalDistance == bestVerticalDistance && horizontalDistance >= bestHorizontalDistance)
                        continue;

                    bestVerticalDistance = verticalDistance;
                    bestHorizontalDistance = horizontalDistance;
                    bestOffset = after ? glyph.End : glyph.Start;
                }
            }

            return bestOffset;
        }

        internal IReadOnlyList<UIBox2> GetHighlights(int from, int to)
        {
            if (from != _highlightStart || to != _highlightEnd)
                UpdateHighlights(from, to);

            return _highlights;
        }

        private void UpdateHighlights(int from, int to)
        {
            _highlightStart = from;
            _highlightEnd = to;
            _highlights.Clear();

            foreach (var row in _rows)
            {
                if (_glyphs[row.First].Start >= to)
                    break;
                if (_glyphs[row.End - 1].Start < from)
                    continue;

                int? left = null;
                var right = 0;
                for (var index = row.First; index < row.End; index++)
                {
                    var glyph = _glyphs[index];
                    if (glyph.Start >= to)
                        break;
                    if (glyph.Start < from)
                        continue;

                    // An inline control can leave a gap between adjacent characters.
                    if (left is { } start && glyph.Left > right)
                    {
                        AddSpan(row, start, right);
                        left = null;
                    }

                    right = left is null ? glyph.Right : Math.Max(right, glyph.Right);
                    left ??= glyph.Left;
                }

                if (left is { } lastStart)
                    AddSpan(row, lastStart, right);
            }
        }

        private void AddSpan(SelectionRow row, int left, int right)
            => _highlights.Add(new UIBox2(left, row.Top, right, row.Top + row.Height));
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
