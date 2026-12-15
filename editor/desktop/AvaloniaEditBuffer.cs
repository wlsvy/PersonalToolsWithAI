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
        // GetVisualPosition is in document coordinates; GetPosition is documented as view coordinates. Try that first, and accept
        // a result only if it moved the right way; otherwise null → the engine falls back to text-line j/k instead of freezing.
        var target = PointToOffset(_stickyX, y, dir, offset);
        if (target is null) return null;
        _stickyAt = target.Value;
        return target;
    }

    int? PointToOffset(double x, double y, int dir, int from)
    {
        var view = area.TextView;
        foreach (var (px, py) in new[] { (x - view.ScrollOffset.X, y - view.ScrollOffset.Y), (x, y) })
        {
            if (view.GetPosition(new Avalonia.Point(px, py)) is not { } p) continue;
            var t = area.Document.GetOffset(p.Location);
            if (dir > 0 ? t > from : t < from) return t;
        }
        return null;
    }

    /// Ctrl+D / Ctrl+U: the caret keeps its place on screen while the view scrolls half a screen (vim's 'scroll').
    public int? HalfPage(int offset, int dir)
    {
        var view = area.TextView;
        view.EnsureVisualLines();
        var half = view.Bounds.Height / 2;
        var at = view.GetVisualPosition(new TextViewPosition(area.Document.GetLocation(offset)), AvaloniaEdit.Rendering.VisualYPosition.LineMiddle);
        var y = Math.Clamp(at.Y + dir * half, 0, Math.Max(0, view.DocumentHeight - 1));
        var scroll = Math.Clamp(view.ScrollOffset.Y + dir * half, 0, Math.Max(0, view.DocumentHeight - view.Bounds.Height));
        var target = view.GetPosition(new Avalonia.Point(at.X - view.ScrollOffset.X, y - view.ScrollOffset.Y)) is { } p ? area.Document.GetOffset(p.Location) : offset;
        // After the caret is set (its BringCaretToView may nudge the view), put the view where vim would.
        Avalonia.Threading.Dispatcher.UIThread.Post(() => ((Avalonia.Controls.Primitives.IScrollable)view).Offset = new Avalonia.Vector(view.ScrollOffset.X, scroll),
            Avalonia.Threading.DispatcherPriority.Background);
        _stickyAt = -1;
        return target;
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
