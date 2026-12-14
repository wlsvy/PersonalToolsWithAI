# Stage 3 — minimal vim engine (AI)

요약: [vim.md](vim.md)

Implemented 2026-12-14. Default strategy `PhysicalImeReset` (user choice, before the checklist ran).

## Files
| file | role |
|---|---|
| `core/IVimBuffer.cs` | `Text`, `Caret`, `Replace`, `Select(start,end)` (equal = clear), `BeginUndoGroup/EndUndoGroup` (nest), `int? Undo()/Redo()` (offset of change), `Visible` (start,end) |
| `core/VimEngine.cs` | `Handle(token) -> bool`, `Mode`, `Register`, `Hop`/`HopTyped`, `Pending`, `Changed` event, static `HopLabels(n)` |
| `core/VimKey.cs` | chord → token; US shift map (`4`+Shift → `$`) |
| `core.tests/VimEngineTests.cs` | `StringVimBuffer` (snapshot undo, `Visible` = whole text); table tests with `|` as caret |
| `desktop/AvaloniaEditBuffer.cs` | `Document.Replace`, `Selection.Create`/`ClearSelection`, `UndoStack.StartUndoGroup/EndUndoGroup/Undo/Redo` (void; guarded by `CanUndo/CanRedo`; change offset tracked via `Document.Changed`), `Visible` from `TextView.VisualLines` fully inside the viewport |
| `desktop/HopRenderer.cs` | `IBackgroundRenderer` on `KnownLayer.Caret`; `#FDE047` box + bold label rest at `GetVisualPosition(..., LineTop) - ScrollOffset` |
| `desktop/ProbeWindow.axaml.cs` | KeyDown → `KeyNormalizer.ToVim` → `_vim.Handle`; handled → `e.Handled`. Non-insert: swallow everything but navigation keys and Meta chords; `TextInput` blocked unless Insert. `Changed` → caret style (`OverstrikeMode`), IME strategy, status, `InvalidateLayer(Caret)` |

## Engine rules
- Insert mode: only `<Esc>` is handled (EndUndoGroup, caret left 1 unless at line start); everything else returns false → AvaloniaEdit types it (IME included).
- Insert Enter is handled by the window: inserts `"\n"` itself, because AvaloniaEdit uses `Environment.NewLine` ("\r\n" on Windows) when the document has no line break. Engine assumes `\n` line ends; `\r` only counts as blank for word classes.
- Pending state: `_op` (d/c/y), `_g`. `<Esc>` clears both (and leaves visual). `g` + non-`g` drops the operator.
- `Motion(Target, Linewise, Inclusive, Want)`; `Motion.Fail` (Target -1) cancels a pending operator (`dj` on last line does nothing).
- Sticky column `_want` (null = caret column; `$` sets int.MaxValue); only j/k keep it.
- Normal/visual caret never on `\n` unless the line is empty (`MoveTo`).
- Word classes: blank / word (`char.IsLetterOrDigit` incl. Hangul, `_`) / punctuation; big words = any non-blank. Empty line counts as a word for `w`/`b`.
- Exclusive charwise motion ending at a later line's start ends at the previous line's end (`dw` on last word).
- `cw`/`cW` on a non-blank → `ce`/`cE`.
- `$` on an empty line is an empty exclusive motion (so `D`/`C` keep the line).
- Linewise register text always ends with `\n`. `dd` on the last line removes the preceding `\n`. `p` after the last line inserts `"\n" + text[..^1]`.
- `J`: removes `\n` + leading blanks of next line, inserts one space unless current line is empty/ends in blank or next line is empty.
- Undo groups: every insert entry (`i a I A o O c C cc`) opens one group, closed by Esc; single edits are one undo step each.
- Visual: `_anchor`; charwise selection `[min, max+1)`, linewise full lines incl. `\n`. `d x y c` → exit visual then `Operate` with an inclusive (or linewise) motion. `o` swaps ends.
- Hop (`s`, HopWord): targets = word starts (class change, non-blank) within `Visible`, excluding the caret. 0 targets → cancel; 1 → jump at once. Labels from `asdfghjklqweruiopzxcvnm` (same as rss `Hop.Keys`), fixed length so none is a prefix. Typed lowercase letters narrow; exact match → `Apply(new Motion(target))` (exclusive, so it works after an operator and in visual); any other key cancels hop and pending operator. Duplicated from rss on purpose (plan: no shared code).

## Verified
- `dotnet run --project editor/core.tests` on Windows: 77/77.
- `dotnet build editor/desktop` on Windows (0 warnings); the app starts.
- Not verified: pressing keys in the app on either OS, hop label placement, undo grouping with AvaloniaEdit typing, macOS anything for this stage.

## Not doing
Counts, text objects, `.`, `/` search, ex line, multiple registers, system clipboard (answer #2), replace mode `R`, auto-indent on `o`/`O`/Enter, `f t` char motions, hop variants other than HopWord.
