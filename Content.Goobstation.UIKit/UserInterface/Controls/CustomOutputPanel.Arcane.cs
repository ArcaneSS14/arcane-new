// Arcane-Start
using System.Text;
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
        if (clearAnchor)
        {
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

            var textBox = entry.CardAccent == null ? box : CardTextBox(box, entry);
            var textOffset = entryOffset + (entry.CardAccent == null ? 0 : CardTextInset(entry));
            if (entryOffset + entry.Height >= 0 &&
                entry.FindTextOffset(_tagManager, font, textBox, textOffset, _scrollBar.PixelSize.X, UIScale, position,
                    ref bestVerticalDistance, ref bestHorizontalDistance) is { } offset)
            {
                best = new TextPosition(index, offset);
            }

            entryOffset += entry.Height + separation;
        }

        return best;
    }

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

        if (selection.Length != 0)
            _clipboard.SetText(selection.ToString());
    }
}
// Arcane-End
