# Workspace: directory · files · buffers (AI)

요약: [workspace.md](workspace.md)

User request 2026-12-14; done before stages 4–7.

## Files
| file | role |
|---|---|
| `core/BufferTree.cs` | `BufferTree.Build(root, (Id, Path?)[]) -> List<BufferRow(Prefix, Label, IsDirectory, BufferId)>` |
| `core.tests/BufferTreeTests.cs` | guides/compaction/order, ordinal sort, `[No Name]`, outside root |
| `desktop/EditorBuffer.cs` | `EditorBuffer` (Id, Path?, `TextDocument`, Caret, newline/BOM, `Load`, `Save`, `IsModified`) and `Settings` (json) |
| `desktop/ProbeWindow.Buffers.cs` | `SidebarRow`, buffer list, working directory, open/new/save/close/delete, switch, sidebar refresh, toast |
| `core/Fuzzy.cs` | `Fuzzy.Score(query, text) -> Match(Score, Positions)?`, `Fuzzy.Filter(query, items, text, limit)` |
| `core.tests/FuzzyTests.cs` | positions (boundary/consecutive preference, Hangul, multi-term), no-match, smart case, ordering |
| `desktop/ProbeWindow.Palette.cs` | palette as command list / fuzzy pickers (`FindFiles`, `FindBuffers`) / choice prompt (`ShowChoices`) / text prompt (`ShowInput`); global keys |
| `desktop/ProbeWindow.Layout.cs` | splitter widths, log show/hide, persisted in `Settings` |
| `desktop/ProbeWindow.Help.cs` | `HelpSections` table → help overlay |
| `desktop/ProbeWindow.axaml` | `Layout` columns `280,4,*,4,480` = sidebar, splitter, editor, splitter, log; overlays `Palette`, `Help`, `ToastBox` |

## Buffers
- Session restore + start-up dashboard: see [startup.ai.md](startup.ai.md). `ShowBuffer` / `Remove` / naming a `[No Name]` call `SaveSession()`; `ShowBuffer` and `SwitchTo` hide the dashboard.
- One `VimEngine` + one `AvaloniaEditBuffer` for the whole window; buffers swap `Editor.Document` (`AvaloniaEditBuffer` reads `area.Document` live). Register is shared (vim behaviour), undo stack is per `TextDocument`.
- `ShowBuffer`: `_vim.Handle(<Esc>)` first (closes the old document's insert undo group, leaves visual/pending/hop), save caret, swap document, restore caret (clamped).
- Ids from `_nextBufferId`, never reused. Order for Ctrl+Tab = open order.
- Opening a file while the current buffer is an untouched empty `[No Name]` replaces it. Closing the last buffer opens a new empty `[No Name]`.
- Already-open path → switch (path compare ignores case on Windows/macOS).
- `IsModified = !UndoStack.IsOriginalFile`; `UndoStack.PropertyChanged(IsOriginalFile)` → `RefreshBuffers()`.

## Files on disk
- Load: bytes → strict UTF-8 (`throwOnInvalidBytes`; non-UTF-8 like CP949 is refused with a toast, never opened → no corrupting save). BOM remembered. Newline = `\r\n` if present, else `\n`, else `Environment.NewLine`; document always `\n`.
- Save: `\n` → original newline, BOM re-added, write `path + ".saving~"`, `File.Move(overwrite: true)`, `MarkAsOriginalFile()`.
- New file: name relative to cwd (absolute allowed) → create dirs + empty file → open; existing → just open.
- Save of `[No Name]`: name prompt; refuses an existing path.
- Close modified: choices save+close / close without saving / cancel. Delete: choices cancel (first, default) / delete → `File.Delete` (no recycle bin) → close buffer.
- Window `Closing` with modified buffers: cancel close, choices cancel / save all (stops at an unnamed one) / quit without saving; `_closeConfirmed` lets the second `Close()` through.
- IO errors → red toast, buffer state unchanged.

## Working directory
- Palette "작업 디렉터리 설정" or `<leader>cd` → `StorageProvider.OpenFolderPickerAsync` (starts at current cwd) → `Settings.WorkingDirectory` saved to `ApplicationData/editor/settings.json` (`%APPDATA%` Windows, `~/Library/Application Support` macOS). Default: user profile.
- Used for: sidebar root/header, new-file / save-as base, file picker start, relative names in status/toasts.

## Vertical tab
- `BufferTree.Build`: folders (SortedDictionary, ordinal) before files (ordinal, then id); single-child folder chains merge with `Path.DirectorySeparatorChar`; buffers outside root → folder row = full directory; `[No Name]` at top level. Prefix guides: children `├ `/`└ `, descendants `│ `/`  `; top-level rows have none.
- Row: monospace prefix (Muted) · Material icon (folder / markdown / code by extension / file) · label (current buffer Bold) · `#id` (BufferNumber pink) · `●` modified (orange).
- `BufferList` not focusable; `Tapped` → switch, refocus editor. Programmatic selection guarded by `_syncingSidebar`.

## Fuzzy matching (`core/Fuzzy.cs`, added 2026-12-14)
- fzf-like: query split on spaces, every term must match (any order); each term = best subsequence alignment by DP O(|term|·|text|). Score: +16 per char, +8 word boundary (after `/ \ _ - . space ( :`, camelCase step, text start), +12 consecutive, +8 first char, −1 per gap char (leading gap capped at 10). Smart case per term (uppercase → exact).
- `Filter`: score desc, then shorter text, then input order; `limit` (palette shows 200).
- Hangul matches whole syllables; 초성 matching not done (ponytail note in code).

## Palette search and pickers
- `PaletteCommand(Func<string> Title, Action Run, string Hint = "")`; search text = `Title + " " + Hint`. Commands carry English names in `Hint` ("Save file write", "Set working directory cd", …), so Korean or English both match. Render: title + muted hint, matched chars bold in `Heading` color (Inlines/Run per item, max 200 items).
- Keys in the palette: ↑/↓, Ctrl+N/Ctrl+P (telescope), Enter, Esc, tap.
- `<leader>ff` / `<leader>fb` (user's telescope maps): engine `HostLeaderSequences` {"ff","fb"} + `LeaderCommand` event (core); `<leader>f` waits for the next key, a non-sequence key drops the leader.
- `FindFiles`: `Task.Run(ListFiles(cwd))` → items with precomputed relative path → `OpenPath`. Skips hidden/system/reparse entries (`EnumerationOptions.AttributesToSkip`), dot-names, `node_modules bin obj Library TestResults`; stops at 50,000 files (placeholder says so). Result ignored if the palette closed or cwd changed meanwhile. No `.gitignore` parsing (ponytail; upgrade: `rg --files` when available or a gitignore matcher).
- `FindBuffers`: buffers by relative path, hint `#id` (+ `●`).

## Pane widths (`ProbeWindow.Layout.cs`, added 2026-12-14)
- GridSplitters (cols 1 and 3) are transparent and light up on `:pointerover` (rss/desk: no divider lines), cursor `SizeWestEast`.
- MinWidth: sidebar 140, editor 240, log 220 (log MinWidth only while shown, else a hidden column would stay open).
- `Settings.SidebarWidth`, `LogWidth`, `LogVisible` restored in `InitLayout`, saved on `Closed` (ActualWidth).

## Keys (window-level tunnel, `OnGlobalKey`)
| key | action |
|---|---|
| Ctrl/Cmd+Shift+P | palette toggle |
| F1 | help toggle (also `?` in normal mode with nothing pending, from `OnKeyDown`) |
| Ctrl/Cmd+S | save current |
| Ctrl+Tab / Ctrl+Shift+Tab | next / previous buffer (Ctrl on both OS, rss/desk rule) |

## rss/desk rules applied
Help popup `?`/F1 · Ctrl+Tab tabs · toast top-center of the edit panel (2.5 s, error red 6 s) · transparent splitters (no divider lines) · Material path icons · UI font `Pretendard, Apple SD Gothic Neo, Malgun Gothic, Segoe UI` Medium (editor stays monospace). Deviation: the bottom vim mode line stays (mode, pending, file, ●); strategy/IME/OS moved to `LogInfo` in the log panel. Not applied: acrylic/pastel background, title bar removal, settings popup.

## Selection color
`TextArea.SelectionBrush = #487C9EC9` (low-saturation blue, alpha), `SelectionForeground = null`, `SelectionBorder = null`.
Chat panel: `ProbeWindow.axaml` `Window.Styles` `SelectableTextBlock` sets the same `SelectionBrush` (default was the saturated system accent) and `Background=Transparent` so the whole block is hit-testable and a drag can start in blank space (a null-Background TextBlock only hits on glyphs).

## Verified
- Windows: core tests (incl. BufferTree) pass, desktop builds 0 warnings, app starts.
- Not verified: any interaction (open/save/delete/switch/help/toast) on either OS; macOS pickers and settings path.

## Not doing
File explorer tree, `.gitignore`-aware file listing, file preview pane (telescope preview), terminals section, recycle bin, encodings other than UTF-8, file watching (external changes).
