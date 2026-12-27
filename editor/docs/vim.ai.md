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
- Search: `/text` `?text` (Prompt with PromptKind `/` `?`), Enter → `Apply(SearchMotion)` so operators work; `n`/`N`; `Esc` hides highlight (`SearchShown`). Smartcase, literal match, wraps. Desktop `SearchHighlight` draws matches. `?` no longer opens Help (F1 does).
- Hop mirrors the user's hop.nvim config (`neovimConfig/lua/plugins/hop.lua`, leader = Space from `init.lua`). Mapped in normal, visual and operator-pending (`_leader` pending flag, `<Space>` token):
  | keys | hop.nvim | targets |
  |---|---|---|
  | `<leader>W` | `hint_words` | word starts (class change, non-blank) in `Visible` |
  | `<leader>w` | `hint_words{current_line_only}` | same, caret line only |
  | `<leader>l` | `hint_lines_skip_whitespace` | first non-blank of each visible line |
  | `<leader>P` | `hint_patterns` | prompt (`Prompt` property; `<BS>` deletes, `<CR>` runs, `<Esc>` cancels) → literal ordinal matches in `Visible` |
- Caret position excluded. 0 targets → cancel; 1 → jump at once. Sorted by (line distance, column distance) from the caret. Labels: keys `etovxqpdygfblzhckisuran` (`case_insensitive = false`); `HopLabels(n)` keeps the first keys as single labels and turns the fewest last keys into prefixes (recursive), then stable-sorts by length → prefix-free, shortest for the closest.
- Typed lowercase letters narrow; exact match → `Apply(new Motion(target))` (exclusive charwise); any other key cancels hop and pending operator. `multi_windows` n/a (no window management).
- Pattern prompt is ASCII-only in practice: normal mode discards IME compositions, so Hangul can't be typed there.

## Screen rows, half page, wrap (E27, 2026-12-15; mirrors neovimConfig/init.lua)
- `IVimBuffer` default members (tests need not implement): `int? ScreenRow(int offset, int dir)`, `int? HalfPage(int offset, int dir)`; null = unsupported → j/k fall back to `Vertical` (text lines), `<C-d>/<C-u>` do nothing.
- Engine: `j`/`k` with no operator → `ScreenRow` (init.lua maps j/k to gj/gk when count == 0; this engine has no counts). With an operator → `Vertical` (linewise). `<C-d>`/`<C-u>` only without an operator; `d<C-d>` drops the operator. Screen moves reset `_want`.
- Host (`AvaloniaEditBuffer`): ScreenRow = `TextView.GetVisualPosition(..., LineTop/LineBottom)` of the caret row, then `GetPosition(stickyX, bottom + 1 | top − 1)`; sticky x kept while the caret stays at the offset it last returned. HalfPage = caret target `GetPosition(x, y ± Bounds.Height/2)`; view `IScrollable.Offset` set by a Background-priority post so the caret's `BringCaretToView` cannot undo it.
- Wrap: `<leader>vw` (`ProbeWindow.Markdown.cs ToggleWrap`) flips `TextEditor.WordWrap` with `Options.InheritWordWrapIndentation = true` (breakindent); off by default, not persisted (as in nvim). Toast like nvim's print.
- Tests: `VimEngineTests.JkUseScreenRowsWhenTheHostHasThem`, `CtrlDuMoveByTheHostsHalfPage` (fake geometry via `StringVimBuffer.Rows/HalfPages`).
- Viewport alignment (`E40`, 2026-12-28): `VimScroll { Top, Center, Bottom }` and `IVimBuffer.ScrollLine(VimScroll)` (default no-op). Pending `_z` (`Pending` shows `"z"`, only when `_op == null`; `dz` drops `_op`): `zz`/`zt`/`zb` keep caret column & sticky `_want`, `z.`/`z<CR>`/`z-` move caret to `FirstNonBlank` first (updating visual selection when in visual mode). `AvaloniaEditBuffer.ScrollCaret(TextArea, VimScroll)` uses `Caret.Position` visual `LineTop`/`LineBottom` (works on wrapped rows, tall headings, tables), clamps against `AllowScrollBelowDocument` extent (`DocumentHeight + min(ViewportHeight, DocumentHeight) - DefaultLineHeight - ViewportHeight`) so lines near EOF still rise to mid-viewport with empty space below, calls `ILogicalScrollable.RaiseScrollInvalidated` to keep `ScrollViewer` synced, and posts a Background settle pass for off-screen variable-height lines. Reused by `ProbeWindow.CenterCaret` (`GoToLine` and palette "현재 줄 화면 중앙으로 (zz)").

## Text objects (2026-12-15)
- `_obj` pending (`i`/`a`) after an operator or in charwise visual; resolved in `Command` before leader handling. Objects return an inclusive `(start,end)`; `ip/ap` are linewise (`ParagraphObject`, `vip` enters VisualLine).
- `WordObject`, `PairObject` (b B ( ) { } [ ] < >, nesting-aware, multi-line; inner drops the `{
` / `
}` lines but stays charwise), `QuoteObject` (same line, no escapes), `SentenceObject` (. ! ? + closers + whitespace, inside the paragraph), `TagObject` (regex scan, innermost, void tags skipped).
- Host: `Ctrl/Cmd+1` focuses the editor (`OnGlobalKey`).

## Verified
- `dotnet run --project editor/core.tests` on Windows: 92/92 (after hop config).
- `dotnet build editor/desktop` on Windows (0 warnings); the app starts.
- Not verified: pressing keys in the app on either OS, hop label placement, undo grouping with AvaloniaEdit typing, macOS anything for this stage.

## Not doing
Counts, `.`, ex line, multiple registers, system clipboard (answer #2), replace mode `R`, auto-indent on `o`/`O`/Enter, `f t` char motions, hop variants not in the user's config.
