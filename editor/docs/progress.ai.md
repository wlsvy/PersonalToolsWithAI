# Progress (AI)

요약: [progress.md](progress.md)

Updated: 2026-12-14

## Status
| Stage | State | Doc |
|---|---|---|
| 1 IME probe | done; preedit verified on macOS | [ime.ai.md](ime.ai.md) |
| 2 checklist → strategy | checklist not run; default set to `PhysicalImeReset` by user | [ime-results.md](ime-results.md) |
| 3 vim engine | implemented; user checked the basics (2026-12-14) | [vim.ai.md](vim.ai.md) |
| 4 virtual text | planned, open questions | [plan.ai.md](plan.ai.md) |
| 5 grep + right reference panel | planned; method to come from user | [plan.ai.md](plan.ai.md) |
| 6 rendering (markdown, highlight) | planned | [plan.ai.md](plan.ai.md) |
| 7 web | possible | [plan.ai.md](plan.ai.md) |
| 8 workspace (cwd, files, buffers, vertical tab, help) | implemented; build + launch only | [workspace.ai.md](workspace.ai.md) |

## Files (current)
```
editor/core/VimKey.cs                       FromChord(base char, shift, ctrl, meta) -> vim token | null; US shift map
editor/core/IVimBuffer.cs                   buffer abstraction for the engine
editor/core/VimEngine.cs                    modes, motions, operators, put/join/undo, visual, hop
editor/core.tests/VimKeyTests.cs            chord table
editor/core.tests/VimEngineTests.cs         table tests + StringVimBuffer
editor/desktop/Program.cs                   App + AvaloniaEdit Fluent theme include
editor/desktop/KeyNormalizer.cs             Strategy {Symbol, Physical, PhysicalImeOff, PhysicalImeReset}; KeyEventArgs -> chord (letters, digits, punctuation)
editor/desktop/ProbeWindow.axaml(.cs)       editor + event log; keys → VimEngine; F2 cycles strategy; insert Enter inserts "\n"
editor/desktop/ProbeWindow.Palette.cs       palette / choice + text prompt / global keys
editor/desktop/ProbeWindow.Buffers.cs       cwd, buffers, files, vertical tab, toast
editor/desktop/ProbeWindow.Help.cs          shortcut guide
editor/desktop/EditorBuffer.cs              buffer document + file I/O; Settings json
editor/core/BufferTree.cs                   buffer list as folder tree (+ core.tests/BufferTreeTests.cs)
editor/core/Fuzzy.cs                        fzf-style matcher (+ core.tests/FuzzyTests.cs)
editor/desktop/ProbeWindow.Layout.cs        pane widths, log toggle, persisted
editor/desktop/AvaloniaEditBuffer.cs        IVimBuffer over TextArea
editor/desktop/HopRenderer.cs               hop labels
editor/desktop/PreeditInputMethodClient.cs  replaces AvaloniaEdit IME client; inline zero-length preedit element; DiscardComposition (RequestReset) for PhysicalImeReset
editor/desktop/ImeIndicator.cs              한/A badge right of caret; Windows imm32 / macOS TIS, polled 150 ms
```

## Verified
- macOS: build, core tests (9/9 at the time), app launch, preedit + caret (user, 2026-12-14).
- Windows: `dotnet run --project editor/core.tests` 107/107, `dotnet build editor/desktop` 0 warnings, app starts (2026-12-14, after fuzzy pickers + pane widths).
- User checked the basic vim/hop/palette behaviour (2026-12-14).
- AvaloniaEdit 12.0.0 builds with Avalonia 12.2.0.
- Instance handler on `TextInputMethodClientRequestedEvent` does override AvaloniaEdit's class handler (macOS called our `SetPreeditText`).

## Not verified
- Workspace interactions (open/save/delete/switch/help/toast, fuzzy pickers, splitter widths) on either OS; macOS pickers and settings path.
- IME badge and `PhysicalImeReset` on macOS.
- macOS build of everything after the preedit work.
- ime.md checklist items 1–5 on either OS.

## Findings worth upstreaming (AvaloniaEdit 12.0.0)
1. `TextAreaTextInputMethodClient`: `SupportsPreedit => false`, empty `SetPreeditText` → composing text invisible.
2. `FormattedTextElement(FormattedText, int)`: `CreateTextRun` reads `Text` (null) instead of the `FormattedText` → `ArgumentNullException('text')`.

## Next
Manual workspace test on both OS → ime.md checklist → answer plan.md 열린 질문 → design stage 4 (virtual text) / 5 (grep) docs.
