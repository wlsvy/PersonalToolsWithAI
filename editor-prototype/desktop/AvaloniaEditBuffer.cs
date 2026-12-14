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
