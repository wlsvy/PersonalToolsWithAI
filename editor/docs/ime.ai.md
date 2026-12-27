# Stage 1 — IME probe (AI)

요약: [ime.md](ime.md)

## Window (`desktop/ProbeWindow.axaml`)
- `Grid` 2 columns: left `AvaloniaEdit.TextEditor` (monospace font, `ShowLineNumbers=true`), right `ListBox` log (last 200 lines, newest at bottom, auto-scroll). Button "Copy log" → clipboard (all lines joined `\n`).
- Status bar: `NORMAL|INSERT · strategy=<name> · ime=<on|off>`.
- Initial mode NORMAL, strategy `PhysicalImeReset` (was `Physical` until stage 3).
- Since stage 3 the "Mode logic" below is replaced by `core/VimEngine` (see vim.ai.md); event capture and strategies are unchanged.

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
| `PhysicalImeReset` | `e.PhysicalKey` | Default. Outside INSERT mode, all composing jamo is unconditionally discarded (`PreeditInputMethodClient.Discard()` clears preedit and calls `RequestReset()` on mode exit, focus return, and every non-insert key). On macOS, `InputMethod.SetIsInputMethodEnabled(TextArea, insert)` also detaches the IME client outside INSERT so `AvnView` never sends normal-mode keys to `NSTextInputContext` (Gureum/Apple Korean IME stays in `한` without starting any composition). On Windows, `IsInputMethodEnabled` stays `true` (Avalonia Win32 `DisableImm`/`EnableImm` calls `ImmCreateContext()`, resetting `한` → `A`) and `DiscardComposition` resets `Imm32` immediately. |

Why `Physical` alone is not enough: the OS feeds keys to the IME before the app (Windows: IME sees the key in the message loop and the app gets `Key.ImeProcessed`/VK_PROCESSKEY; macOS: Avalonia routes the NSEvent through `NSTextInputContext` which calls `setMarkedText`). `e.Handled = true` in KeyDown cannot undo a composition the IME already started. Latin layouts have no composition, so the key arrives as a plain KeyDown + TextInput the app can block.
Reset semantics per OS (cancel vs commit) unverified; a commit arrives as `TextInput`, blocked in NORMAL. `RequestReset()` may re-enter `SetPreeditText(null)` synchronously — harmless (no-op).

Physical → token:
- `PhysicalKey.A..Z` → `'a'+n`, uppercase when `KeyModifiers.Shift`.
- `Escape` → `<Esc>`; `Control` + `BracketLeft` → `<Esc>`; `Control` + letter → `<C-x>`.
- `KeyNormalizer.ResolveKey(KeyEventArgs)` is the single place that resolves `Key.ImeProcessed` back to its logical `Key` via `PhysicalKey` (used by `ToVim`, global shortcuts, and non-composing overlay keys). Normal/visual mode never translates keys to Hangul jamo; all jamo composition lives strictly in INSERT mode and real `TextBox` inputs.
- Anything with `Meta` → not a vim key (return null, don't handle) so Cmd shortcuts survive on mac.
- If `PhysicalKey == None` (platform didn't report) fall back to `e.Key` A–Z (same as `HopKey`). Log `phys-fallback`.
- shortcut: QWERTY positions assumed; upgrade to `KeySymbol` when it is ASCII if a non-QWERTY user appears.

## Mode logic (probe only)
- NORMAL: `h/j/k/l` → move caret (`TextArea.Caret` line/column, clamp); `i` → INSERT; all other tokens → log `unmapped`, handled. Non-vim keys (null token) pass through.
- INSERT: `<Esc>` → NORMAL (move caret left 1 if column > 1, vim behaviour), handled. Everything else passes to AvaloniaEdit.
- Do NOT mark Esc handled before logging; log the event order so checklist item 2/3 (Esc during composition) is visible: whether `TextInput` (commit) arrives before/after `KeyDown Escape`, or whether KeyDown Escape arrives at all.
- Normal-mode caret: thin caret is fine in stage 1; block caret is stage 3.

## IME state badge (`desktop/ImeIndicator.cs`, user request 2026-12-14)
- `ImeIndicator : IBackgroundRenderer` on `KnownLayer.Caret`; draws `한` (SeaGreen) / `A` (SlateGray), 9pt, at `Caret.CalculateCaretRectangle().Right + 2` minus `TextView.ScrollOffset`. Only while `TextArea.IsFocused`.
- Redraw: `Caret.PositionChanged` → `InvalidateLayer`; `DispatcherTimer` 150 ms polls `ImeState.IsKorean`, invalidates + raises `Changed` only on change. Probe logs `ImeState  한|A`.
- `ImeState.IsKorean(TopLevel) -> bool?` (null = unknown → no badge):
  | OS | source | Korean when |
  |---|---|---|
  | Windows | `imm32` `ImmGetContext(hwnd)` + `ImmGetConversionStatus` | `conversion & IME_CMODE_NATIVE (1)`; no context (IME disabled, e.g. `PhysicalImeOff`) → false |
  | macOS | Carbon `TISCopyCurrentKeyboardInputSource` + `kTISNotifySelectedKeyboardInputSourceChanged` observer (fallback `NSTextInputContext.selectedKeyboardInputSource`) | ID contains `Korean`, `Hangul`, `Hangeul`, or Gureum Korean layouts (`Gureum` + `.han`, e.g. `org.youknowone.inputmethod.Gureum.han2`) |
  | other | — | null |
- `CFStringGetCString` returns `Boolean` (1 byte) → `[return: MarshalAs(UnmanagedType.U1)]`. Release the TIS source with `CFRelease`; the property CFString is not owned.
- Known: badge overlaps preedit while composing. On macOS `PhysicalImeOff` still shows `한` (OS source unchanged); on Windows it shows `A` (context detached).
- Upgrade path if polling lag shows: Windows `WM_IME_NOTIFY`/`IMN_SETCONVERSIONMODE` via `Win32Properties.AddWndProcHookCallback`; macOS `kTISNotifySelectedKeyboardInputSourceChanged`.
- Verified: builds on Windows (0 warnings). Runtime unverified on both OS.

## Cross-OS notes
- P/Invoke only in `desktop/ImeIndicator.cs`, guarded by `OperatingSystem.IsWindows()/IsMacOS()`. Everything else is Avalonia cross-platform.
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
