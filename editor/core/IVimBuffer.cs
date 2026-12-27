namespace EditorCore;

/// Vertical viewport placement for vim's z scroll commands (zt / zz / zb).
public enum VimScroll { Top, Center, Bottom }

/// The text the vim engine edits. Offsets are into Text; lines end with '\n'.
public interface IVimBuffer
{
    string Text { get; }
    int Caret { get; set; }
    void Replace(int offset, int length, string text);
    /// Shows [start, end) as selected; start == end clears it.
    void Select(int start, int end);
    /// Groups edits (and typing in insert mode) into one undo step. Calls nest.
    void BeginUndoGroup();
    void EndUndoGroup();
    /// Offset of the undone/redone change, or null when there was nothing to undo/redo.
    int? Undo();
    int? Redo();
    /// [start, end) of the text on screen, for hop labels.
    (int Start, int End) Visible { get; }
    /// gj / gk: the offset one screen row below (dir 1) or above (-1), keeping the on-screen x across repeated moves.
    /// null = no screen rows here (e.g. tests) → j / k move by text lines.
    int? ScreenRow(int offset, int dir) => null;
    /// Ctrl+D / Ctrl+U: scrolls half a screen down (1) or up (-1) and returns where the caret goes; null = not supported.
    int? HalfPage(int offset, int dir) => null;
    /// zz / zt / zb: scrolls the viewport so the caret row sits at the center, top, or bottom (even near EOF).
    void ScrollLine(VimScroll place) { }
}
