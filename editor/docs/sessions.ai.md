# Sessions: save · load · delete (AI)

요약: [sessions.md](sessions.md)

Request E11 (2026-12-14). Status: implemented 2026-12-15 (`desktop/Sessions.cs`, `desktop/ProbeWindow.Sessions.cs`, `core/SessionName.cs` + `core.tests/SessionNameTests.cs`). `SessionName.IsValid` rejects Windows' invalid set `/ \ : * ? " < > |` on both OS. Shared unsaved-buffer save: `SaveAll(unsaved)` in `ProbeWindow.axaml.cs` (quit and load). `SetWorkingDirectory` also re-saves `last`. Model: resession.nvim as configured in `TIL/neovimConfig/lua/plugins/resession.lua` (`<leader>ss` save, `<leader>sd` delete, `<leader>sl` telescope list, auto-save `last` on `VimLeavePre`).

## Storage
- Dir: `Path.Combine(Environment.GetFolderPath(ApplicationData), "editor", "sessions")`; file `<name>.json`.
- Format (same `JsonSerializerOptions` as `Settings`: indented, relaxed escaping):
```csharp
public sealed record Session(string? WorkingDirectory, List<SessionBuffer> Buffers, string? Current);
```
  `SessionBuffer(Path, Caret)` already exists in `EditorBuffer.cs`.
- Remove `Settings.OpenBuffers` / `Settings.CurrentBuffer` (added today, uncommitted; no migration). `StoreSession` / `SaveSession` / `RestoreSession` in `ProbeWindow.Buffers.cs` become `CaptureSession() -> Session`, `SaveSession(name)`, `LoadSession(Session)`.
- New file `desktop/Sessions.cs`: `static class Sessions { string Dir; IEnumerable<(string Name, DateTime Modified)> List(); Session? Read(name); void Write(name, Session); void Delete(name); bool IsValidName(string) }`. Write = temp file + `File.Move(overwrite)` like `EditorBuffer.Save`.
- Name rules: trimmed, non-empty, no `Path.GetInvalidFileNameChars()`, plus reject `/ \ :` explicitly (Windows/macOS differ in the invalid list), not `.`/`..`, max 100 chars. Case: two names differing only in case are the same file on macOS/Windows; compare with `PathComparison` when listing / prefilling.

## Behaviour
- `_sessionName` (string?, null = none) = the session last loaded or saved by name; start-up loads `last` but leaves `_sessionName = null` so `Space ss` asks for a fresh name.
- Auto `last`: where `SaveSession()` is called today (end of `ShowBuffer`, `Remove`, naming a `[No Name]`), plus `Closed` (final carets) → `Sessions.Write("last", CaptureSession())`. Errors → log line only (as today).
- Start-up (`InitBuffers`): `Sessions.Read("last")` → `LoadSession` without the unsaved prompt (nothing open yet). Dashboard still shows first (startup.ai.md).
- `<leader>ss`: `ShowInput("세션 저장 (이름)", _sessionName ?? "", name => …)`; invalid name → red toast; existing → overwrite without asking (resession behaviour); writing `last` by hand is allowed. Toast "세션 저장: name".
- `<leader>sl`: `ShowList("세션 불러오기", items)` with `PaletteCommand(() => name, () => Load(name), hint = modified "yyyy-MM-dd HH:mm" + buffer count)`, newest first, `last` included. Empty → toast "저장된 세션이 없어요".
- Load(name): unsaved buffers → `ShowChoices` like `OnClosing` (취소 / 모두 저장하고 불러오기 / 저장하지 않고 불러오기). Then: `_vim.Handle(Esc)`, clear `_buffers` (`_current = null!`), cwd = session cwd if `Directory.Exists` (save `Settings.WorkingDirectory` too), open buffers (skip failures, count → toast as in `RestoreSession`), show current or first or empty `[No Name]`, `_sessionName = name`, `HideDashboard()` (load means "go work"), toast "세션 불러옴: name".
- `<leader>sd`: list → `ShowChoices($"세션 {name}을 지울까요?", [취소, 지우기])` → `Sessions.Delete`; if it was `_sessionName` → null.
- Leader: `HostLeaderSequences.UnionWith(["ss", "sl", "sd"])`; `LeaderCommand` switch. Check no conflict with existing `s`-leader maps (none today).
- Palette: "세션 저장 (Space ss)" hint "Session save", "세션 불러오기 (Space sl)" hint "Session load list restore", "세션 지우기 (Space sd)" hint "Session delete". Icon menu (chrome.ai.md): submenu 세션.
- Help: group "세션" with the three keys + "앱을 끄면 last로 자동 저장, 켜면 last를 열어요".

## Tests
- Session logic that needs no UI goes in core only if it grows; for now `Sessions.IsValidName` is the only branchy part → put `SessionName.IsValid` in `core/` with a small test (`core.tests/SessionNameTests.cs`): empty, spaces, `a/b`, `a:b`, `..`, Korean name ok, 101 chars.

## Cross-OS
- Paths via `Path.Combine` + `GetFolderPath(ApplicationData)` (macOS `~/Library/Application Support/editor/sessions`, Windows `%APPDATA%\editor\sessions`). Session files store OS-native full paths; a session saved on one OS is not meant to load on the other (files are per machine anyway).

## Verify
- `dotnet test editor/core.tests`, `dotnet build editor/desktop`.
- macOS run: save `work`, open another file, `Space sl` → `work` restores list + cwd + carets; `Space sd` removes; quit/relaunch restores `last`; unsaved-buffer prompt on load.

## Not doing
Per-directory auto sessions, saving window/pane layout in sessions, session rename, migration of today's `Settings.OpenBuffers`.
