using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using EditorCore;

namespace EditorDesktop;

/// IVimBuffer over an AvaloniaEdit TextArea.
sealed class AvaloniaEditBuffer(TextArea area) : IVimBuffer
{
    // ponytail: Document.Text builds a string per call; fine for probe-sized text, switch the engine to line accessors for big files.
    public string Text => area.Document.Text;

    public int Caret
    {
        get => area.Caret.Offset;
        set
        {
            area.Caret.Offset = value;
            area.Caret.BringCaretToView();
        }
    }

    public void Replace(int offset, int length, string text) => area.Document.Replace(offset, length, text);

    public void Select(int start, int end)
    {
        if (start == end) area.ClearSelection();
        else area.Selection = Selection.Create(area, start, end);
    }

    public void BeginUndoGroup() => area.Document.UndoStack.StartUndoGroup();
    public void EndUndoGroup() => area.Document.UndoStack.EndUndoGroup();
    public int? Undo() => area.Document.UndoStack.CanUndo ? FirstChange(area.Document.UndoStack.Undo) : null;
    public int? Redo() => area.Document.UndoStack.CanRedo ? FirstChange(area.Document.UndoStack.Redo) : null;

    /// vim puts the caret where the undone change was; AvaloniaEdit leaves it where it is, so track the changes.
    int? FirstChange(Action act)
    {
        int? at = null;
        void OnChanged(object? sender, DocumentChangeEventArgs e) => at = Math.Min(at ?? int.MaxValue, e.Offset);
        area.Document.Changed += OnChanged;
        try { act(); }
        finally { area.Document.Changed -= OnChanged; }
        return at;
    }

    double _stickyX;
    int _stickyAt = -1; // offset ScreenRow last returned; moving again from there keeps the x

    /// gj / gk by geometry: the point just below / above the caret's screen row at the remembered x. Works the same
    /// with or without word wrap, and with taller heading rows or concealed text.
    public int? ScreenRow(int offset, int dir)
    {
        var view = area.TextView;
        view.EnsureVisualLines();
        var location = new TextViewPosition(area.Document.GetLocation(offset));
        var top = view.GetVisualPosition(location, AvaloniaEdit.Rendering.VisualYPosition.LineTop);
        var bottom = view.GetVisualPosition(location, AvaloniaEdit.Rendering.VisualYPosition.LineBottom);
        if (offset != _stickyAt) _stickyX = top.X;
        var y = dir > 0 ? bottom.Y + 1 : top.Y - 1;
        if (y < 0 || y >= view.DocumentHeight) return offset; // first / last row: stay
        // GetVisualPosition and GetPosition both use document coordinates (AvaloniaEdit's mouse handler adds ScrollOffset).
        // Accept only a move the right way; otherwise null → the engine falls back to text-line j/k instead of freezing.
        if (view.GetPosition(new Avalonia.Point(_stickyX, y)) is not { } p) return null;
        var target = area.Document.GetOffset(p.Location);
        if (dir > 0 ? target <= offset : target >= offset) return null;
        _stickyAt = target;
        return target;
    }

    /// Ctrl+D / Ctrl+U: the caret keeps its place on screen while the view scrolls half a screen (vim's 'scroll').
    public int? HalfPage(int offset, int dir)
    {
        var view = area.TextView;
        view.EnsureVisualLines();
        var half = view.Bounds.Height / 2;
        var at = view.GetVisualPosition(new TextViewPosition(area.Document.GetLocation(offset)), AvaloniaEdit.Rendering.VisualYPosition.LineMiddle);
        var y = Math.Clamp(at.Y + dir * half, 0, Math.Max(0, view.DocumentHeight - 1));
        var maxScroll = Math.Max(view.ScrollOffset.Y, Math.Max(0, view.DocumentHeight - view.Bounds.Height));
        var scroll = Math.Clamp(view.ScrollOffset.Y + dir * half, 0, maxScroll);
        var target = view.GetPosition(new Avalonia.Point(at.X, y)) is { } p ? area.Document.GetOffset(p.Location) : offset;
        // After the caret is set (its BringCaretToView may nudge the view), put the view where vim would.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            var scrollable = (Avalonia.Controls.Primitives.ILogicalScrollable)view;
            scrollable.Offset = new Avalonia.Vector(view.ScrollOffset.X, scroll);
            scrollable.RaiseScrollInvalidated(EventArgs.Empty);
        }, Avalonia.Threading.DispatcherPriority.Background);
        _stickyAt = -1;
        return target;
    }

    public void ScrollLine(VimScroll place) => ScrollCaret(area, place);

    /// Scrolls the viewport so the caret's visual row sits at Top / Center / Bottom, allowing empty space below EOF
    /// (AvaloniaEdit's AllowScrollBelowDocument) and syncing ILogicalScrollable so the ScrollViewer thumb & wheel stay aligned.
    public static void ScrollCaret(TextArea area, VimScroll place)
    {
        var view = area.TextView;
        if (area.Document == null || view.Bounds.Height <= 0) return;
        view.Options.AllowScrollBelowDocument = true;
        double TargetY()
        {
            view.EnsureVisualLines();
            var top = view.GetVisualPosition(area.Caret.Position, AvaloniaEdit.Rendering.VisualYPosition.LineTop).Y;
            var bottom = view.GetVisualPosition(area.Caret.Position, AvaloniaEdit.Rendering.VisualYPosition.LineBottom).Y;
            var raw = place switch
            {
                VimScroll.Top => top,
                VimScroll.Bottom => bottom - view.Bounds.Height,
                _ => (top + bottom - view.Bounds.Height) / 2,
            };
            var extra = Math.Max(0, Math.Min(view.Bounds.Height, view.DocumentHeight) - view.DefaultLineHeight);
            var max = Math.Max(0, view.DocumentHeight + extra - view.Bounds.Height);
            return Math.Clamp(raw, 0, max);
        }
        var scrollable = (Avalonia.Controls.Primitives.ILogicalScrollable)view;
        var y = TargetY();
        scrollable.Offset = new Avalonia.Vector(view.ScrollOffset.X, y);
        if (y <= Math.Max(0, scrollable.Extent.Height - scrollable.Viewport.Height))
            scrollable.RaiseScrollInvalidated(EventArgs.Empty);
        // Off-screen lines use estimated heights until measured; settle once layout runs unless something else scrolled meanwhile.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (area.Document == null || view.Bounds.Height <= 0) return;
            if (Math.Abs(view.ScrollOffset.Y - y) < 1)
            {
                var settled = TargetY();
                if (Math.Abs(settled - view.ScrollOffset.Y) >= 0.5)
                    scrollable.Offset = new Avalonia.Vector(view.ScrollOffset.X, settled);
            }
            scrollable.RaiseScrollInvalidated(EventArgs.Empty);
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// Lines fully inside the viewport.
    public (int Start, int End) Visible
    {
        get
        {
            var view = area.TextView;
            view.EnsureVisualLines();
            double top = view.ScrollOffset.Y, bottom = top + view.Bounds.Height;
            var lines = view.VisualLines.Where(l => l.VisualTop >= top - 1 && l.VisualTop + l.Height <= bottom + 1).ToList();
            return lines.Count == 0 ? (0, 0) : (lines[0].FirstDocumentLine.Offset, lines[^1].LastDocumentLine.EndOffset);
        }
    }
}
