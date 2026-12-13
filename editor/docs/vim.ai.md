# Stage 3 — minimal vim engine (AI)

요약: [vim.md](vim.md)

Starts only after stage 1 results pick a strategy.

## IVimBuffer (core)
```csharp
public interface IVimBuffer
{
    string Text { get; }                 // or line accessors if perf matters; start simple
    int Caret { get; set; }              // offset
    int LineOf(int offset); int LineStart(int line); int LineEnd(int line); int LineCount { get; }
    void Replace(int offset, int length, string text);
    void Select(int start, int end, bool linewise); void ClearSelection();
    void BeginUndoGroup(); void EndUndoGroup(); void Undo(); void Redo();
    void SetCaretStyle(bool block);
}
```
- Test double: `StringVimBuffer` in core.tests (string + simple undo stack of snapshots).
- Desktop impl `AvaloniaEditBuffer`: `TextDocument.Replace`, `TextDocument.UndoStack.StartUndoGroup/EndUndoGroup/Undo/Redo` (verify names in AvaloniaEdit 12 xml), `TextArea.Selection = Selection.Create(...)`; linewise → extend to full lines.
- Block caret: set `TextArea.Caret.CaretBrush` transparent in NORMAL and draw a char-cell rectangle via `IBackgroundRenderer` (KnownLayer.Caret) at caret; INSERT restores. Verify AvaloniaEdit 12 caret API first; if a built-in overstrike/block caret exists, use it.

## Engine
- `VimEngine.Handle(VimKey key) -> bool handled`. Modes: Normal, Insert, Visual(charwise|linewise).
- Pending-prefix buffer for `g`, `d`, `y` (same idea as `_keyPrefix` in `rss/desk/MainWindow.Keys.cs`). Any non-continuing key clears it.
- Shape: `Motion` = func(buffer, caret) -> (target, linewise, inclusive). `Operator` (d, y) applied to [caret, target). `dd`/`yy` = operator + "current line" motion. Keep this shape so counts/text objects slot in later; do not implement them.
- Register: one unnamed `(string text, bool linewise)`. `p`: linewise → insert after current line end + "\n"; charwise → after caret.
- Motions:
  - `w` next word start, `b` prev word start, `e` word end. Word classes: whitespace / word chars (`char.IsLetterOrDigit || '_'`, Hangul counts as word) / punctuation. Cross lines.
  - `0` line start, `$` last char of line, `gg` doc start, `G` last line start.
  - `j/k` keep desired column (sticky column reset by horizontal moves).
- Normal mode caret never sits on the "\n" (clamp to last char unless empty line).
- Insert: `i` before caret, `a` after, `A` line end, `o` new line below. Enter Insert → `BeginUndoGroup`; Esc → `EndUndoGroup`, caret left 1.
- `x` deletes char under caret into register (charwise). `u`/`<C-r>` → Undo/Redo.
- Visual: anchor + caret; motions extend; `d`/`y` operate then back to Normal; `<Esc>` cancels.

## Tests (core.tests, xunit.v3)
Table tests on `StringVimBuffer`: each motion incl. line/doc edges and empty lines; `dd` on last line; `yy`+`p` linewise; `x`+`p` charwise; insert session undone by single `u`; visual `V`+`d`; prefix cleared by unrelated key; Hangul word motion.

## Not doing
Counts, text objects, `.`, search, ex line, multiple registers, system clipboard (unless answer #2 changes it), replace mode `R`.
