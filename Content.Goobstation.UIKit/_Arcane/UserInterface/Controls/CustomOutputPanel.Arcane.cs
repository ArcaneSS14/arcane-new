using System.Text;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Input;

namespace Content.Goobstation.UIKit.UserInterface.Controls;

public sealed partial class CustomOutputPanel
{
    [Dependency] private IClipboardManager _clipboard = default!;

    private TextPosition _selectionAnchor;
    private TextPosition _selectionEnd;
    private TextPosition? _shiftAnchor;
    private Vector2? _dragPosition;
    private bool _followAfterDrag;
    private EntrySelectionCache? _selectionLayoutCache;
    private Dictionary<int, PreparedSelection>? _selectionHighlights;

    private readonly record struct PreparedSelection(int From, int To, IReadOnlyList<UIBox2> Spans,
        CustomRichTextEntry.InlineControlWidth[] ControlWidths);

    // Bounded by recent selection work, not the size of the chat history.
    private sealed class EntrySelectionCache
    {
        private const int Capacity = 64;
        private const int GeometryBudget = 16384;
        private readonly Dictionary<int, LinkedListNode<CachedLayout>> _entries = new();
        private readonly LinkedList<CachedLayout> _recency = new();
        private int _geometrySize;

        private readonly record struct CachedLayout(int Index, FormattedMessage Message, uint Revision, Font Font,
            float Scale, CustomRichTextEntry.SelectionLayout Layout);

        internal CustomRichTextEntry.SelectionLayout Get(int index, in CustomRichTextEntry entry,
            MarkupTagManager tagManager, Font font, float scale)
        {
            if (_entries.TryGetValue(index, out var existing))
            {
                var cached = existing.Value;
                if (ReferenceEquals(cached.Message, entry.Message) && cached.Revision == entry.SelectionLayoutRevision &&
                    ReferenceEquals(cached.Font, font) && cached.Scale == scale &&
                    CustomRichTextEntry.InlineControlWidth.Matches(cached.Layout.ControlWidths))
                {
                    _recency.Remove(existing);
                    _recency.AddLast(existing);
                    return cached.Layout;
                }

                Remove(existing);
            }

            var layout = new CustomRichTextEntry.SelectionLayout(entry, tagManager, font, scale);
            var size = layout.GeometrySize;
            if (size > GeometryBudget)
                return layout;

            while (_entries.Count >= Capacity || _geometrySize + size > GeometryBudget)
                Remove(_recency.First!);

            _entries.Add(index, _recency.AddLast(new CachedLayout(index, entry.Message, entry.SelectionLayoutRevision,
                font, scale, layout)));
            _geometrySize += size;
            return layout;
        }

        private void Remove(LinkedListNode<CachedLayout> node)
        {
            _entries.Remove(node.Value.Index);
            _geometrySize -= node.Value.Layout.GeometrySize;
            _recency.Remove(node);
        }
    }

    private CustomRichTextEntry.SelectionLayout GetSelectionLayout(int index, in CustomRichTextEntry entry, Font font)
        => (_selectionLayoutCache ??= new EntrySelectionCache()).Get(index, entry, _tagManager, font, UIScale);

    private void MeasureSelectionControls(in CustomRichTextEntry entry, float availableWidth)
    {
        if (entry.Controls is not { Count: > 0 } controls)
            return;

        var size = new Vector2(Math.Max(0, availableWidth) / UIScale, float.PositiveInfinity);
        foreach (var control in controls.Values)
        {
            control.Visible = true;
            if (!control.IsMeasureValid)
                control.Measure(size);
        }
    }

    private PreparedSelection PrepareSelection(int index, in CustomRichTextEntry entry, Font font, int from, int to)
    {
        var layout = GetSelectionLayout(index, entry, font);
        return new PreparedSelection(from, to, layout.GetHighlights(from, to), layout.ControlWidths);
    }

    private IReadOnlyList<UIBox2>? GetPreparedHighlights(int index, in CustomRichTextEntry entry, Font font, float width)
    {
        if (_selectionHighlights == null || !_selectionHighlights.TryGetValue(index, out var prepared))
            return null;

        if (prepared.ControlWidths.Length == 0)
            return prepared.Spans;

        // An inline control can change width while the pointer and message stay unchanged.
        MeasureSelectionControls(entry, width);
        if (!CustomRichTextEntry.InlineControlWidth.Matches(prepared.ControlWidths))
        {
            prepared = PrepareSelection(index, entry, font, prepared.From, prepared.To);
            _selectionHighlights[index] = prepared;
        }

        return prepared.Spans;
    }

    private readonly record struct TextPosition(int Entry, int Offset) : IComparable<TextPosition>
    {
        public int CompareTo(TextPosition other) => (Entry, Offset).CompareTo((other.Entry, other.Offset));
    }

    private (TextPosition Start, TextPosition End) OrderedSelection => _selectionAnchor.CompareTo(_selectionEnd) <= 0
        ? (_selectionAnchor, _selectionEnd)
        : (_selectionEnd, _selectionAnchor);

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Handled)
            return;

        if (args.Function == EngineKeyFunctions.UIClick || args.Function == EngineKeyFunctions.TextCursorSelect)
        {
            if (FindTextPosition(args.RelativePixelPosition) is not { } position)
                return;

            if (args.Function == EngineKeyFunctions.UIClick)
            {
                _shiftAnchor = position;
                _selectionAnchor = position;
            }
            else if (_shiftAnchor is { } anchor && anchor.Entry >= 0 && anchor.Entry < _entries.Count)
            {
                _selectionAnchor = anchor;
            }
            else
            {
                _shiftAnchor = position;
                _selectionAnchor = position;
            }

            _selectionEnd = position;
            if (_dragPosition == null)
            {
                _followAfterDrag = ScrollFollowing && _scrollBar.IsAtEnd;
                if (_followAfterDrag)
                    _scrollBar.ValueTarget = _scrollBar.Value;
            }

            _dragPosition = args.RelativePixelPosition;
            GrabKeyboardFocus();
            RefreshSelectionHighlights();
            args.Handle();
        }
        else if (args.Function == EngineKeyFunctions.TextCopy && HasKeyboardFocus())
        {
            CopySelection();
            args.Handle();
        }
        else if (args.Function == EngineKeyFunctions.TextReleaseFocus && HasKeyboardFocus())
        {
            _shiftAnchor = null;
            ReleaseKeyboardFocus();
            args.Handle();
        }
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (_dragPosition != null &&
            (args.Function == EngineKeyFunctions.UIClick || args.Function == EngineKeyFunctions.TextCursorSelect))
        {
            MoveSelection(args.RelativePixelPosition);
            FinishPointerSelection();
        }
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        if (_dragPosition != null)
            MoveSelection(args.RelativePixelPosition);
    }

    protected override void ControlFocusExited()
    {
        base.ControlFocusExited();
        if (_dragPosition != null)
            FinishPointerSelection();
    }

    private void FinishPointerSelection()
    {
        FinishSelectionDrag();
        if (_selectionAnchor == _selectionEnd && HasKeyboardFocus())
            ReleaseKeyboardFocus();
    }

    private void FinishSelectionDrag()
    {
        _dragPosition = null;
        var follow = _followAfterDrag;
        _followAfterDrag = false;
        if (follow && ScrollFollowing)
            ScrollToBottom();
    }

    protected override void KeyboardFocusExited()
    {
        base.KeyboardFocusExited();
        ClearSelection();
    }

    private void ClearSelection(bool clearAnchor = false)
    {
        _selectionAnchor = default;
        _selectionEnd = default;
        _selectionHighlights = null;
        if (clearAnchor)
        {
            _selectionLayoutCache = null;
            _shiftAnchor = null;
            _followAfterDrag = false;
        }

        FinishSelectionDrag();
    }

    private void MoveSelection(Vector2 position)
    {
        if (_dragPosition == position)
            return;

        _dragPosition = position;
        RefreshDraggedSelection();
    }

    private void RefreshDraggedSelection()
    {
        if (_dragPosition is { } position && FindTextPosition(position) is { } end)
            _selectionEnd = end;

        RefreshSelectionHighlights();
    }

    private void RefreshSelectionHighlights()
    {
        if (_selectionAnchor == _selectionEnd)
        {
            _selectionHighlights = null;
            return;
        }

        var (start, end) = OrderedSelection;
        var highlights = _selectionHighlights ??= new Dictionary<int, PreparedSelection>();
        highlights.Clear();

        var box = _getContentBox();
        var font = _getFont();
        var separation = font.GetLineSeparation(UIScale);
        var entryOffset = -_scrollBar.Value;
        var index = -1;
        foreach (ref var entry in _entries)
        {
            index++;
            if (index > end.Entry || entryOffset > box.Height)
                break;

            if (index >= start.Entry && entryOffset + entry.Height >= 0)
            {
                var from = index == start.Entry ? start.Offset : 0;
                var to = index == end.Entry ? end.Offset : int.MaxValue;
                if (from < to)
                {
                    var (textBox, _) = ResolveEntryTextLayout(box, entryOffset, entry, UIScale);
                    MeasureSelectionControls(entry, textBox.Width);
                    var prepared = PrepareSelection(index, entry, font, from, to);
                    if (prepared.Spans.Count != 0)
                        highlights.Add(index, prepared);
                }
            }

            entryOffset += entry.Height + separation;
        }
    }

    private TextPosition? FindTextPosition(Vector2 position)
    {
        var box = _getContentBox();
        position.Y = Math.Clamp(position.Y, 0, PixelSize.Y);
        var font = _getFont();
        var separation = font.GetLineSeparation(UIScale);
        var entryOffset = -_scrollBar.Value;
        var bestVerticalDistance = float.PositiveInfinity;
        var bestHorizontalDistance = float.PositiveInfinity;
        TextPosition? best = null;

        var index = -1;
        foreach (ref var entry in _entries)
        {
            index++;
            var top = box.Top + entryOffset;
            if (top > box.Bottom || top - position.Y > bestVerticalDistance)
                break;

            if (entryOffset + entry.Height >= 0)
            {
                var (textBox, textOffset) = ResolveEntryTextLayout(box, entryOffset, entry, UIScale);
                MeasureSelectionControls(entry, textBox.Width);
                var layout = GetSelectionLayout(index, entry, font);
                var origin = entry.GetSelectionOrigin(textBox, textOffset, _scrollBar.PixelSize.X, UIScale);
                if (layout.FindOffset(origin, textBox, position, entry.CardMarqueeOffset,
                    ref bestVerticalDistance, ref bestHorizontalDistance) is { } offset)
                {
                    best = new TextPosition(index, offset);
                }
            }

            entryOffset += entry.Height + separation;
        }

        return best;
    }

    /// <summary>
    /// Raised after requesting a clipboard write for a non-empty chat selection.
    /// </summary>
    public event Action? SelectionCopied;

    private void CopySelection()
    {
        var (start, end) = OrderedSelection;
        if (start == end)
            return;

        var selection = new StringBuilder();
        for (var index = start.Entry; index <= end.Entry; index++)
        {
            if (index > start.Entry)
                selection.Append('\n');

            var plainText = _entries[index].GetSelectableText(_tagManager);
            var from = index == start.Entry ? Math.Min(start.Offset, plainText.Length) : 0;
            var to = index == end.Entry ? Math.Min(end.Offset, plainText.Length) : plainText.Length;
            selection.Append(plainText, from, to - from);
        }

        if (selection.Length == 0)
            return;

        _clipboard.SetText(selection.ToString());
        SelectionCopied?.Invoke();
    }
}
