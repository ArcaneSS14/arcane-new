// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Client.UserInterface.RichText;

namespace Content.Goobstation.UIKit.UserInterface.Controls;

public sealed partial class CustomOutputPanel : Control
{
    [Dependency] private MarkupTagManager _tagManager = default!;
    [Dependency] private IEntityManager _entManager = default!;

    public const string StylePropertyStyleBox = "stylebox";

    private readonly CustomRingBufferList<CustomRichTextEntry> _entries = new();
    private bool _isAtBottom = true;

    private int _totalContentHeight;
    private bool _firstLine = true;
    private StyleBox? _styleBoxOverride;
    private VScrollBar _scrollBar;

    public bool ScrollFollowing { get; set; } = true;

    private bool _invalidOnVisible;

    public CustomOutputPanel()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = Control.MouseFilterMode.Pass;
        RectClipContent = true;
        // Arcane-Start
        CanKeyboardFocus = true;
        DefaultCursorShape = CursorShape.IBeam;
        // Arcane-End

        _scrollBar = new VScrollBar
        {
            Name = "_v_scroll",
            HorizontalAlignment = Control.HAlignment.Right
        };
        AddChild(_scrollBar);
        // Arcane-Edit-Start
        _scrollBar.OnValueChanged += _ =>
        {
            _isAtBottom = _scrollBar.IsAtEnd;
            RefreshDraggedSelection();
        };
        // Arcane-Edit-End
    }

    public int EntryCount => _entries.Count;

    // Arcane-Edit-Start
    /// <summary>
    /// Replaces the last entry's repeat counter, preserving inline controls for formatting-only counters.
    /// </summary>
    public void UpdateLastRepeat(FormattedMessage suffix)
    {
        var lastIndex = _entries.Count - 1;
        var entry = _entries[lastIndex];
        var oldHeight = entry.Height;
        entry.SetRepeatSuffix(suffix, _tagManager);
        entry.Update(_tagManager, _getFont(), _getContentBox().Width, UIScale);
        _entries[lastIndex] = entry;

        _totalContentHeight += entry.Height - oldHeight;
        _scrollBar.MaxValue = Math.Max(_scrollBar.Page, _totalContentHeight);
        if (_isAtBottom && ScrollFollowing && _dragPosition == null)
        {
            _scrollBar.MoveToEnd();
        }

        RefreshDraggedSelection();
    }
    // Arcane-Edit-End

    public StyleBox? StyleBoxOverride
    {
        get => _styleBoxOverride;
        set
        {
            _styleBoxOverride = value;
            InvalidateMeasure();
            _invalidateEntries();
        }
    }

    public void Clear()
    {
        // Arcane-Start
        ClearSelection(clearAnchor: true);
        ReleaseKeyboardFocus();
        // Arcane-End
        _firstLine = true;
        foreach (var entry in _entries)
        {
            entry.RemoveControls();
        }

        _entries.Clear();
        _totalContentHeight = 0;
        _scrollBar.MaxValue = Math.Max(_scrollBar.Page, _totalContentHeight);
        _scrollBar.Value = 0;
    }

    /* // Arcane-Edit-Start: Remove unused upstream entry deletion helper.
    public void RemoveEntry(Index index)
    {
        var entry = _entries[index];
        entry.RemoveControls();
        _entries.RemoveAt(index.GetOffset(_entries.Count));

        var font = _getFont();
        _totalContentHeight -= entry.Height + font.GetLineSeparation(UIScale);
        if (_entries.Count == 0)
        {
            Clear();
        }

        _scrollBar.MaxValue = Math.Max(_scrollBar.Page, _totalContentHeight);
    }
    */ // Arcane-Edit-End

    public void AddText(string text)
    {
        var msg = new FormattedMessage();
        msg.AddText(text);
        AddMessage(msg, null);
    }

    public void AddMessage(FormattedMessage message)
    {
        AddMessage(message, CustomRichTextEntry.DefaultTags);
    }

    public void AddMessage(FormattedMessage message, Type[]? tagsAllowed)
    {
        var entry = new CustomRichTextEntry(message, this, _tagManager, _entManager, tagsAllowed);
        // Arcane-Start: Share entry insertion with decorated output
        AppendEntry(entry);
    }

    private void AppendEntry(CustomRichTextEntry entry)
    {
        // Arcane-End
        MeasureOutputEntry(ref entry, _getFont(), _getContentBox().Width); // Arcane-Edit: entry.Update(...) > MeasureOutputEntry(...)
        _entries.Add(entry);
        var font = _getFont();
        _totalContentHeight += entry.Height;
        if (_firstLine)
        {
            _firstLine = false;
        }
        else
        {
            _totalContentHeight += font.GetLineSeparation(UIScale);
        }

        _scrollBar.MaxValue = Math.Max(_scrollBar.Page, _totalContentHeight);
        if (_isAtBottom && ScrollFollowing && _dragPosition == null) // Arcane-Edit: _isAtBottom && ScrollFollowing > _isAtBottom && ScrollFollowing && _dragPosition == null
        {
            _scrollBar.MoveToEnd();
        }
        RefreshDraggedSelection(); // Arcane
    }

    public void ScrollToBottom()
    {
        _scrollBar.MoveToEnd();
        _isAtBottom = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        var entryIndex = -1; // Arcane

        var style = _getStyleBox();
        var font = _getFont();
        var lineSeparation = font.GetLineSeparation(UIScale);
        style?.Draw(handle, PixelSizeBox, UIScale);
        var contentBox = _getContentBox();

        var entryOffset = -_scrollBar.Value;

        // A stack for format tags.
        // This stack contains the format tag to RETURN TO when popped off.
        // So when a new color tag gets hit this stack gets the previous color pushed on.
        var context = new MarkupDrawingContext(this, 2);

        foreach (ref var entry in _entries)
        {
            entryIndex++; // Arcane
            if (entryOffset + entry.Height < 0)
            {
                // Controls within the entry are the children of this control, which means they are drawn separately
                // after this Draw call, so we have to mark them as invisible to prevent them from being drawn.
                //
                // An alternative option is to ensure that the control position updating logic in entry.Draw is always
                // run, and then setting RectClipContent = true to use scissor box testing to handle the controls
                // visibility
                entry.HideControls();
                entryOffset += entry.Height + lineSeparation;
                continue;
            }

            if (entryOffset > contentBox.Height)
            {
                entry.HideControls();
                continue;
            }

            // Arcane-Start
            if (entry.CardAccent is { } accent)
            {
                AdvanceCardMarquee(ref entry, entryIndex);
                DrawCard(handle, font, contentBox, entryOffset, entry, accent);
            }

            var (textBox, textOffset) = ResolveEntryTextLayout(contentBox, entryOffset, entry, UIScale);
            // Arcane-End
            // Arcane-Edit-Start: Draw the glyphs and prepared selection in the same inset box.
            entry.Draw(_tagManager, handle, font, textBox, textOffset, _scrollBar.PixelSize, context, UIScale,
                selection: GetPreparedHighlights(entryIndex, entry, font, textBox.Width));
            // Arcane-Edit-End

            entryOffset += entry.Height + lineSeparation;
        }
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);

        if (MathHelper.CloseToPercent(0, args.Delta.Y))
        {
            return;
        }

        _scrollBar.ValueTarget -= _getScrollSpeed() * args.Delta.Y;

        // Arcane-Start: Respect explicit scrolling rather than snapping back at the end of selection.
        if (_dragPosition != null)
            _followAfterDrag = ScrollFollowing && _scrollBar.IsAtEnd;
        // Arcane-End
    }

    protected override void Resized()
    {
        base.Resized();

        var styleBoxSize = _getStyleBox()?.MinimumSize.Y ?? 0;

        _scrollBar.Page = UIScale * (Height - styleBoxSize);
        _invalidateEntries();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        return _getStyleBox()?.MinimumSize ?? Vector2.Zero;
    }

    // Arcane-Start: Inline controls get their own measured bounds in CustomRichTextEntry.
    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        _scrollBar.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        return finalSize;
    }
    // Arcane-End

    public void _invalidateEntries()
    {
        _totalContentHeight = 0;
        var font = _getFont();
        var sizeX = _getContentBox().Width;
        foreach (ref var entry in _entries)
        {
            MeasureOutputEntry(ref entry, font, sizeX); // Arcane-Edit: entry.Update(_tagManager, font, sizeX, UIScale) > MeasureOutputEntry(ref entry, font, sizeX)
            _totalContentHeight += entry.Height + font.GetLineSeparation(UIScale);
        }

        _scrollBar.MaxValue = Math.Max(_scrollBar.Page, _totalContentHeight);
        if (_isAtBottom && ScrollFollowing && _dragPosition == null) // Arcane-Edit: _isAtBottom && ScrollFollowing > _isAtBottom && ScrollFollowing && _dragPosition == null
        {
            _scrollBar.MoveToEnd();
        }
        RefreshDraggedSelection(); // Arcane
    }

    [System.Diagnostics.Contracts.Pure]
    private Font _getFont()
    {
        if (TryGetStyleProperty<Font>("font", out var font))
        {
            return font;
        }

        return UserInterfaceManager.ThemeDefaults.DefaultFont;
    }

    [System.Diagnostics.Contracts.Pure]
    private StyleBox? _getStyleBox()
    {
        if (StyleBoxOverride != null)
        {
            return StyleBoxOverride;
        }

        TryGetStyleProperty<StyleBox>(StylePropertyStyleBox, out var box);
        return box;
    }

    [System.Diagnostics.Contracts.Pure]
    private float _getScrollSpeed()
    {
        // The scroll speed depends on the UI scale because the scroll bar is working with physical pixels.
        return GetScrollSpeed(_getFont(), UIScale);
    }

    [System.Diagnostics.Contracts.Pure]
    private UIBox2 _getContentBox()
    {
        var style = _getStyleBox();
        var box = style?.GetContentBox(PixelSizeBox, UIScale) ?? PixelSizeBox;
        box.Right = Math.Max(box.Left, box.Right - _scrollBar.DesiredPixelSize.X);
        return box;
    }

    protected override void UIScaleChanged()
    {
        // If this control isn't visible, don't invalidate entries immediately.
        // This saves invalidating the debug console if it's hidden,
        // which is a huge boon as auto-scaling changes UI scale a lot in that scenario.
        if (!VisibleInTree)
            _invalidOnVisible = true;
        else
            _invalidateEntries();

        base.UIScaleChanged();
    }

    internal static float GetScrollSpeed(Font font, float scale)
    {
        return font.GetLineHeight(scale) * 2;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        // Due to any number of reasons the entries may be invalidated if added when not visible in the tree.
        // e.g. the control has not had its UI scale set and the messages were added, but the
        // existing ones were valid when the UI scale was set.
        _invalidateEntries();
    }

    protected override void VisibilityChanged(bool newVisible)
    {
        if (newVisible && _invalidOnVisible)
        {
            _invalidateEntries();
            _invalidOnVisible = false;
        }
    }
}
