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
| `desktop/ProbeWindow.Palette.cs` | palette as command list / choice prompt (`ShowChoices`) / text prompt (`ShowInput`); global keys |
| `desktop/ProbeWindow.Help.cs` | `HelpSections` table → help overlay |
| `desktop/ProbeWindow.axaml` | `Layout` columns `280,4,*,4,480` = sidebar, splitter, editor, splitter, log; overlays `Palette`, `Help`, `ToastBox` |

## Buffers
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
- Palette "작업 디렉터리 설정" → `StorageProvider.OpenFolderPickerAsync` (starts at current cwd) → `Settings.WorkingDirectory` saved to `ApplicationData/editor/settings.json` (`%APPDATA%` Windows, `~/.config` macOS). Default: user profile.
- Used for: sidebar root/header, new-file / save-as base, file picker start, relative names in status/toasts.

## Vertical tab
- `BufferTree.Build`: folders (SortedDictionary, ordinal) before files (ordinal, then id); single-child folder chains merge with `Path.DirectorySeparatorChar`; buffers outside root → folder row = full directory; `[No Name]` at top level. Prefix guides: children `├ `/`└ `, descendants `│ `/`  `; top-level rows have none.
- Row: monospace prefix (Muted) · Material icon (folder / markdown / code by extension / file) · label (current buffer Bold) · `#id` (BufferNumber pink) · `●` modified (orange).
- `BufferList` not focusable; `Tapped` → switch, refocus editor. Programmatic selection guarded by `_syncingSidebar`.

## Keys (window-level tunnel, `OnGlobalKey`)
| key | action |
|---|---|
| Ctrl/Cmd+Shift+P | palette toggle |
| F1 | help toggle (also `?` in normal mode with nothing pending, from `OnKeyDown`) |
| Ctrl/Cmd+S | save current |
| Ctrl+Tab / Ctrl+Shift+Tab | next / previous buffer (Ctrl on both OS, rss/desk rule) |

## rss/desk rules applied
Help popup `?`/F1 · Ctrl+Tab tabs · toast bottom-right (2.5 s, error red 6 s) · transparent splitters (no divider lines) · Material path icons · UI font `Pretendard, Apple SD Gothic Neo, Malgun Gothic, Segoe UI` Medium (editor stays monospace). Deviation: the bottom vim mode line stays (mode, pending, file, ●); strategy/IME/OS moved to `LogInfo` in the log panel. Not applied: acrylic/pastel background, title bar removal, settings popup.

## Selection color
`TextArea.SelectionBrush = #487C9EC9` (low-saturation blue, alpha), `SelectionForeground = null`, `SelectionBorder = null`.

## Verified
- Windows: core tests (incl. BufferTree) pass, desktop builds 0 warnings, app starts.
- Not verified: any interaction (open/save/delete/switch/help/toast) on either OS; macOS pickers and settings path.

## Not doing
File explorer tree, fuzzy file finder, terminals section, session restore, recycle bin, encodings other than UTF-8, file watching (external changes).
