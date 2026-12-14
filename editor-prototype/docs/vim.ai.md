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
- Hop mirrors the user's hop.nvim config (`C:\Workspace\TIL\neovimConfig\lua\plugins\hop.lua`, leader = Space from `init.lua`). Mapped in normal, visual and operator-pending (`_leader` pending flag, `<Space>` token):
  | keys | hop.nvim | targets |
  |---|---|---|
  | `<leader>W` | `hint_words` | word starts (class change, non-blank) in `Visible` |
  | `<leader>w` | `hint_words{current_line_only}` | same, caret line only |
  | `<leader>l` | `hint_lines_skip_whitespace` | first non-blank of each visible line |
  | `<leader>P` | `hint_patterns` | prompt (`Prompt` property; `<BS>` deletes, `<CR>` runs, `<Esc>` cancels) → literal ordinal matches in `Visible` |
- Caret position excluded. 0 targets → cancel; 1 → jump at once. Sorted by (line distance, column distance) from the caret. Labels: keys `etovxqpdygfblzhckisuran` (`case_insensitive = false`); `HopLabels(n)` keeps the first keys as single labels and turns the fewest last keys into prefixes (recursive), then stable-sorts by length → prefix-free, shortest for the closest.
- Typed lowercase letters narrow; exact match → `Apply(new Motion(target))` (exclusive charwise); any other key cancels hop and pending operator. `multi_windows` n/a (no window management).
- Pattern prompt is ASCII-only in practice: normal mode discards IME compositions, so Hangul can't be typed there.

## Verified
- `dotnet run --project editor/core.tests` on Windows: 92/92 (after hop config).
- `dotnet build editor/desktop` on Windows (0 warnings); the app starts.
- Not verified: pressing keys in the app on either OS, hop label placement, undo grouping with AvaloniaEdit typing, macOS anything for this stage.

## Not doing
Counts, text objects, `.`, `/` search, ex line, multiple registers, system clipboard (answer #2), replace mode `R`, auto-indent on `o`/`O`/Enter, `f t` char motions, hop variants not in the user's config.
