# Progress (AI)

요약: [progress.md](progress.md)

Updated: 2026-12-14

## Status
| Stage | State | Doc |
|---|---|---|
| 1 IME probe | done; preedit verified on macOS | [ime.ai.md](ime.ai.md) |
| 2 checklist → strategy | not run | [ime-results.md](ime-results.md) |
| 3 vim engine | not started | [vim.ai.md](vim.ai.md) |

## Files (current)
```
editor/core/VimKey.cs                       FromChord(base char, shift, ctrl, meta) -> vim token | null
editor/core.tests/VimKeyTests.cs            9 cases, passing
editor/desktop/Program.cs                   App + AvaloniaEdit Fluent theme include
editor/desktop/KeyNormalizer.cs             Strategy {Symbol, Physical, PhysicalImeOff, PhysicalImeReset}; KeyEventArgs -> chord
editor/desktop/ProbeWindow.axaml(.cs)       editor + event log; NORMAL hjkl/i, INSERT Esc/Ctrl-[; F2 cycles strategy
editor/desktop/PreeditInputMethodClient.cs  replaces AvaloniaEdit IME client; inline zero-length preedit element; DiscardComposition (RequestReset) for PhysicalImeReset
editor/desktop/ImeIndicator.cs              한/A badge right of caret; Windows imm32 / macOS TIS, polled 150 ms
```

## Verified
- macOS: build, `dotnet run --project editor/core.tests` (9/9), app launch, preedit + caret (user, 2026-12-14).
- AvaloniaEdit 12.0.0 builds with Avalonia 12.2.0.
- Instance handler on `TextInputMethodClientRequestedEvent` does override AvaloniaEdit's class handler (macOS called our `SetPreeditText`).

## Not verified
- Anything on Windows (IME badge only built there).
- IME badge at runtime on either OS.
- ime.md checklist items 1–5 on either OS.

## Findings worth upstreaming (AvaloniaEdit 12.0.0)
1. `TextAreaTextInputMethodClient`: `SupportsPreedit => false`, empty `SetPreeditText` → composing text invisible.
2. `FormattedTextElement(FormattedText, int)`: `CreateTextRun` reads `Text` (null) instead of the `FormattedText` → `ArgumentNullException('text')`.

## Next
Run checklist on both OS → fill ime-results.md → pick default `Strategy` and decide OS input-source switching (plan.md extensibility #3) → stage 3 per vim.ai.md.
