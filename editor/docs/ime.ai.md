# Stage 1 — IME probe (AI)

요약: [ime.md](ime.md)

## Window (`desktop/ProbeWindow.axaml`)
- `Grid` 2 columns: left `AvaloniaEdit.TextEditor` (monospace font, `ShowLineNumbers=true`), right `ListBox` log (last 200 lines, newest at bottom, auto-scroll). Button "Copy log" → clipboard (all lines joined `\n`).
- Status bar: `NORMAL|INSERT · strategy=<name> · ime=<on|off>`.
- Initial mode NORMAL, strategy `Physical`.

## Event capture
Attach to `editor.TextArea` with `AddHandler(..., RoutingStrategies.Tunnel, handledEventsToo: true)` so the probe sees events before AvaloniaEdit:
- `KeyDownEvent`: log `KeyDown key=<Key> phys=<PhysicalKey> sym=<KeySymbol ?? "∅"> text=<KeyText ?? "∅"> alt=<AlternateKeyText ?? "∅"> mods=<KeyModifiers> handled=<e.Handled>` then run mode logic.
- `KeyUpEvent`: log only `KeyUp key/phys`.
- `TextInputEvent`: log `TextInput "<e.Text>"`; in NORMAL set `e.Handled = true` (block insertion) and log `blocked`.
- Preedit/composition: if `TextArea` exposes the IME client's preedit (check `TextArea` / `TextInputMethodClient` in AvaloniaEdit 12 source/xml), log `Preedit "<text>"`; if not reachable without subclassing, skip and note it in README.
Escape control chars in log (`\u001b` → `<ESC>`).

## Strategies (`KeyNormalizer`)
Cycle with `F2` (F-keys are free on both OS; read via `e.Key == Key.F2`, mark handled).
| name | normal-mode key source | IME |
|---|---|---|
| `Symbol` | `e.KeySymbol` (rss baseline) | untouched |
| `Physical` | `e.PhysicalKey` | untouched |
| `PhysicalImeOff` | `e.PhysicalKey` | `InputMethod.SetIsInputMethodEnabled(editor.TextArea, false)` on enter NORMAL, `true` on enter INSERT |

Physical → token:
- `PhysicalKey.A..Z` → `'a'+n`, uppercase when `KeyModifiers.Shift`.
- `Escape` → `<Esc>`; `Control` + `BracketLeft` → `<Esc>`; `Control` + letter → `<C-x>`.
- Anything with `Meta` → not a vim key (return null, don't handle) so Cmd shortcuts survive on mac.
- If `PhysicalKey == None` (platform didn't report) fall back to `e.Key` A–Z (same as `HopKey`). Log `phys-fallback`.
- shortcut: QWERTY positions assumed; upgrade to `KeySymbol` when it is ASCII if a non-QWERTY user appears.

## Mode logic (probe only)
- NORMAL: `h/j/k/l` → move caret (`TextArea.Caret` line/column, clamp); `i` → INSERT; all other tokens → log `unmapped`, handled. Non-vim keys (null token) pass through.
- INSERT: `<Esc>` → NORMAL (move caret left 1 if column > 1, vim behaviour), handled. Everything else passes to AvaloniaEdit.
- Do NOT mark Esc handled before logging; log the event order so checklist item 2/3 (Esc during composition) is visible: whether `TextInput` (commit) arrives before/after `KeyDown Escape`, or whether KeyDown Escape arrives at all.
- Normal-mode caret: thin caret is fine in stage 1; block caret is stage 3.

## Cross-OS notes
- No P/Invoke. All APIs used are Avalonia cross-platform.
- Expected platform differences to watch (unverified hypotheses, write results into README):
  - Windows IME may deliver `Key.ImeProcessed` with a real `PhysicalKey`.
  - macOS may swallow Esc while marked text exists (cancels composition, no KeyDown).

## Done when
- `dotnet build editor/desktop` passes on macOS.
- Manual: the 5 checklist items in ime.md run on macOS; log pasted into `editor/docs/ime-results.md` (macOS section). Windows section left for user.
- Unit test (core.tests): `VimKey.FromChord` table incl. Shift, Ctrl-[, Ctrl+letter, Meta→null. `KeyNormalizer` (Avalonia-bound PhysicalKey→char) stays in desktop and is checked through the probe log.
- Preedit: AvaloniaEdit 12.0.0's own client has `SupportsPreedit => false` and an empty `SetPreeditText` (`src/AvaloniaEdit/Editing/TextArea.cs` 1241/1312), so composing Hangul is invisible. `desktop/PreeditInputMethodClient.cs` replaces it:
  - `TextArea.AddHandler(InputElement.TextInputMethodClientRequestedEvent, ...)` sets `e.Client` (instance handler runs after AvaloniaEdit's class handler).
  - `SupportsPreedit => true`; `SetPreeditText` stores text + caret offset and calls `TextView.Redraw()`.
  - Rendering: a `VisualLineElementGenerator` returns a `FormattedTextElement(string, documentLength: 0)` subclass at that offset; underline is set on `TextRunProperties` in `CreateTextRun` (they are assigned after construction). Do not use the `FormattedText` ctor: AvaloniaEdit 12.0's `CreateTextRun` ignores it and throws `ArgumentNullException('text')` (hit on macOS 2026-12-14). Document and undo stack are untouched. Zero-length elements are supported by `VisualLine` (it re-asks generators at offset+1).
  - `CursorRectangle`/`SurroundingText`/`Selection` copied from AvaloniaEdit's client (MIT).
  - Probe logs `Preedit "<text>"` (∅ = cleared).
  - Verified by user on macOS 2026-12-14: preedit renders and caret position looks right. Windows unverified.
  - Upstream candidate: same change inside AvaloniaEdit's `TextAreaTextInputMethodClient`.
- Normal mode also swallows non-vim keys (Enter, Backspace, Tab, digits) except arrows/Home/End/PageUp/PageDown and Meta chords, so nothing edits the text by accident.
