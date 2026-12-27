# vim-style editor — plan (AI)

요약: [plan.md](plan.md)

Sub-docs: [ime.ai.md](ime.ai.md) (stage 1 probe), [vim.ai.md](vim.ai.md) (stage 3 engine), [workspace.ai.md](workspace.ai.md) (stage 8: cwd, files, buffers, vertical tab, help, rss/desk rules), [startup.ai.md](startup.ai.md) (stage 9: session restore, `<leader>cd`; dashboard removed 2026-12-28), [sessions.ai.md](sessions.ai.md) (stage 10), [chrome.ai.md](chrome.ai.md) (stage 11), [images.ai.md](images.ai.md) (stage 12), [chat.ai.md](chat.ai.md) (stage 13: Agent Chat pane & QuickChat). Request log: [requirements.ai.md](requirements.ai.md) (E numbers).

## Decisions
- Approach A: AvaloniaEdit + own vim layer. No nvim embedding.
- Location: `editor/` (user-confirmed 2026-12-14). Standalone; no shared code with `rss/*`, `gcal/*`.
  Code taken from rss (backdrop, MacAppIcon, title bar pattern) is copied, never linked (user 2026-12-15).
- Normal-mode keys read from layout-independent key (`e.PhysicalKey`, fallback `e.Key`), not `e.KeySymbol`. Precedent: `rss/desk/MainWindow.Keys.cs` `HopKey` uses `e.Key` A–Z "works with the Korean IME on". Existing `OnShortcut` uses `KeySymbol` (likely breaks under Korean IME — the probe will show it).

## Extensibility answers (user, 2026-12-14)
1. Split `core` (no Avalonia) + `desktop`. 2. No system clipboard sync. 3. OS input-source switching only if probe results need it.

## Structure
```
editor/
  README.md                     run instructions, both OS
  docs/                         plan / ime / vim (.md + .ai.md)
  core/EditorCore.csproj        net11.0 classlib, no Avalonia dependency
    VimKey.cs                   key token: "h", "G", "$", "<Esc>", "<C-r>" (+ US shift map)
    IVimBuffer.cs               text/caret/selection/undo-group/visible-range abstraction (stage 3)
    VimEngine.cs                modes, motions, operators, visual, hop (stage 3)
  core.tests/EditorCore.Tests.csproj   xunit.v3 4.0.3, OutputType Exe (match rss/server/tests); StringVimBuffer test double
  desktop/EditorDesktop.csproj  net11.0 WinExe, AssemblyName editor-desktop
    Program.cs                  AppBuilder, window
    KeyNormalizer.cs            KeyEventArgs -> VimKey (+ strategy switch for probe)
    AvaloniaEditBuffer.cs       IVimBuffer over AvaloniaEdit TextArea/Document (stage 3)
    HopRenderer.cs              hop labels over the text (stage 3)
    ProbeWindow.axaml(.cs)      editor + mode label + event log (stage 1)
    ProbeWindow.Palette.cs      command palette / choice + text prompt / global keys
    ProbeWindow.Buffers.cs      cwd, buffers, files, vertical tab, toast (stage 8)
    ProbeWindow.Help.cs         shortcut guide (stage 8)
    ProbeWindow.Layout.cs       pane widths, log toggle (stage 8)
    EditorBuffer.cs             buffer (document + file I/O) and Settings (stage 8)
  core/BufferTree.cs            buffer list as folder tree (stage 8)
  core/Fuzzy.cs                 fzf-style matcher for palette / pickers (stage 8)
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

## Command palette (`desktop/ProbeWindow.Palette.cs`)
- Overlay `Border x:Name="Palette"` over `Grid x:Name="Layout"` (axaml `Panel`); background `PaletteBg` theme resource (Light/Dark).
- Shortcut: window-level tunnel KeyDown, `Control+Shift` (Windows) / `Meta+Shift` (macOS) + `PhysicalKey.P` (or `Key.P`) — runs before AvaloniaEdit and the vim layer, toggles the palette.
- `PaletteCommand(Func<string> Title, Action Run)` list; filter = case-insensitive substring of the title; ↑/↓ wrap, Enter runs, Esc closes, tap runs; focusing the editor closes it. Palette input is a normal TextBox (IME works).
- Modes: command list (`ShowList`), choice prompt (`ShowChoices(title, items)`, first item preselected → put the safe choice first), text prompt (`ShowInput(title, initial, submit)`, list hidden). Global keys live in `OnGlobalKey` (see workspace.ai.md).
- Commands: find files, find buffers, cwd, open, new, save, close buffer, delete file, next/prev buffer, help, "디버그 로그 창 열기/닫기" (`ProbeWindow.Layout.cs`). Each has an English hint; filtering is `core/Fuzzy` (see workspace.ai.md).
- Add commands by appending to `_commands` in `InitPalette`; move them to core only when something non-UI needs them.

## Planned, not designed (user request 2026-12-14)
Open questions are in plan.md 열린 질문; do not build before they are answered.
- Stage 4 virtual text: non-document text drawn inline or at end of line (nvim extmark `virt_text`). Mechanism already proven: zero-length `FormattedTextElement` from a `VisualLineElementGenerator` (`desktop/PreeditInputMethodClient.cs`, string ctor only — see ime.ai.md). Likely core shape: `IReadOnlyList<(int Offset, string Text, Placement)>` provider, desktop generator renders; offsets must track edits (AvaloniaEdit `TextAnchor` / `TextSegmentCollection`).
- Stage 5 grep + right reference panel: while writing, live-grep the user's past writing / research notes and show hits in a fixed right side panel. Query method will come from the user incrementally — don't invent one. Folder-wide search needs a backend decision (ripgrep process vs in-proc `Directory.EnumerateFiles` + `Regex`); keep the search behind an interface in core so the trigger/query policy can change. Debounce off the UI thread.
- Stage 6 rendering: markdown rendering, text highlight. User wants fine control → at design time split into small modules (parse → spans → styling → AvaloniaEdit adapters: `DocumentColorizingTransformer` for highlight, `VisualLineElementGenerator` for replaced/concealed text). Parsing stays UI-free in core so it is unit-testable.
  - Markdown links: hide the URL, show the title only (conceal). No conflict with the engine: it works on document offsets; conceal is render-only (an element whose `DocumentLength` covers `](url)` but draws nothing, same mechanism as preedit). Known issues to handle: caret inside concealed text is invisible; j/k sticky column is document-based so the caret jumps sideways on concealed lines; hop targets inside concealed ranges must be skipped (needs a conceal-range query from the renderer to the engine's target filter).
  - Recommended (pending user answer): anti-conceal on the caret line (and lines covered by a visual selection), like render-markdown.nvim; redraw old + new caret lines on `Caret.PositionChanged` (`TextView.Redraw(line)`).
- Stage 7 web (possible): e.g. a headless web page. Nothing decided.

## Direction notes (user, 2026-12-14; no code work)
- No window management (splits, tabs, multiple windows). One fixed layout; the reference panel is a fixed pane.
- Web, rendering, reference panel as above.

## Not doing
See plan.md 범위 (incl. window management). Also no Linux-specific work.
