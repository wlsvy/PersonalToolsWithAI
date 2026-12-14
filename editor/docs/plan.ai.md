# vim-style editor — plan (AI)

요약: [plan.md](plan.md)

Sub-docs: [ime.ai.md](ime.ai.md) (stage 1 probe), [vim.ai.md](vim.ai.md) (stage 3 engine).

## Decisions
- Approach A: AvaloniaEdit + own vim layer. No nvim embedding.
- Location: `editor/` (user-confirmed 2026-12-14). Standalone; no shared code with `rss/*`, `gcal/*`.
- Normal-mode keys read from layout-independent key (`e.PhysicalKey`, fallback `e.Key`), not `e.KeySymbol`. Precedent: `rss/desk/MainWindow.Keys.cs` `HopKey` uses `e.Key` A–Z "works with the Korean IME on". Existing `OnShortcut` uses `KeySymbol` (likely breaks under Korean IME — the probe will show it).

## Extensibility answers (user, 2026-12-14)
1. Split `core` (no Avalonia) + `desktop`. 2. No system clipboard sync. 3. OS input-source switching only if probe results need it.

## Structure
```
editor/
  README.md                     run instructions, both OS
  docs/                         plan / ime / vim (.md + .ai.md)
  core/EditorCore.csproj        net11.0 classlib, no Avalonia dependency
    VimKey.cs                   key token record: "h", "G", "<Esc>", "<C-r>"
    IVimBuffer.cs               text/caret/selection/undo-group abstraction
    VimEngine.cs                mode state machine (stage 3)
  core.tests/EditorCore.Tests.csproj   xunit.v3 4.0.3, OutputType Exe (match rss/server/tests)
  desktop/EditorDesktop.csproj  net11.0 WinExe, AssemblyName editor-desktop
    Program.cs                  AppBuilder, window
    KeyNormalizer.cs            KeyEventArgs -> VimKey (+ strategy switch for probe)
    AvaloniaEditBuffer.cs       IVimBuffer over AvaloniaEdit TextArea/Document (stage 3)
    ProbeWindow.axaml(.cs)      editor + mode label + event log (stage 1)
    PreeditInputMethodClient.cs inline Hangul preedit (stage 1)
    ImeIndicator.cs             한/A badge right of the caret; OS IME state via P/Invoke (stage 1)
```
Key decoding split: `desktop/KeyNormalizer` turns `KeyEventArgs` into a chord (base char + modifiers); `core/VimKey.FromChord` owns what the chord means to vim (tested in core.tests).

## Dependencies
- `Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent` 12.2.0 (same as other apps).
- `Avalonia.AvaloniaEdit` 12.0.0 — nuget dep range `Avalonia [12.0.0, )`, TFMs net8.0/net10.0. Builds with Avalonia 12.2.0 (verified macOS 2026-12-14). Theme include: `avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml`. Package ships no XML docs; API names were read from the assembly (`TextArea.OverstrikeMode`, `Caret.Line/Column/BringCaretToView`, `UndoStack.StartUndoGroup/EndUndoGroup`, `DocumentChangeEventArgs.InsertedText/RemovalLength`).
- No TextMate package.

## Cross-OS rules (repo CLAUDE.md)
- P/Invoke only where Avalonia has no API, guarded with `OperatingSystem.IsMacOS()/IsWindows()`. Current use: IME state badge (`desktop/ImeIndicator.cs`, see ime.ai.md). OS input-source switching only if extensibility answer #3 says so.
- Modifiers: treat `KeyModifiers.Control` as vim `C-` on both OS. `Meta` (mac Cmd / Win key) is never a vim key — pass through so OS shortcuts (Cmd+Q, Cmd+C) still work.
- Report in the final answer which OS was actually tested.

## Verify
- `dotnet build editor/desktop` and `dotnet test --project editor/core.tests` (or `dotnet run --project editor/core.tests`).
- Manual: run the probe on macOS here; Windows run is the user's (state it as unverified).

## Not doing
See plan.md 범위. Also no Linux-specific work.
