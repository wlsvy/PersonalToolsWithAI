# editor/desktop 커서 옆 한/영 배지가 구름입력기에서 `한`/`A`로 안 바뀜

- 날짜: 2026-12-28
- 대상: `editor/desktop`(Avalonia 12.2, .NET 11), macOS, 구름입력기(`org.youknowone.inputmethod.Gureum.han2`), 전환 키 `Ctrl+Space`

## 증상

실제 글자 입력은 `Ctrl+Space`로 한/영 전환이 정상으로 됐지만, 커서 옆의 `한`/`A` 배지(`ImeIndicator`)는 전환되지 않고 `A`로 고정돼 있었습니다.

## 디버깅 과정

| 단계 | 가설 | 확인 방법 | 결과 |
|---|---|---|---|
| 1 | `DispatcherPriority.Background` 폴링이 배경/타이핑 효과 애니메이션(`Normal` 우선순위)에 밀립니다. | 타이머 우선순위를 `Normal`로 올리고 `GotFocus`/`KeyUp`/`TextInput`에서도 갱신했습니다. | 여전히 배지가 바뀌지 않았습니다. |
| 2 | Carbon `TISCopyCurrentKeyboardInputSource()`가 `kTISNotifySelectedKeyboardInputSourceChanged` 알림 없이 호출돼 캐시가 갱신되지 않습니다. | `NSTextInputContext.currentInputContext.selectedKeyboardInputSource`와 `CFNotificationCenter` 분산 알림 구독을 추가하고, 실제 소스 ID를 로그에 출력했습니다. | 알림과 ID 갱신은 정상이었고, 아래 결정적 로그가 찍혔습니다. |
| 3 | 로그에서 실제 입력 소스 ID를 확인했습니다. | 디버그 로그의 `ImeSource` 줄을 확인했습니다. | `appkit=org.youknowone.inputmethod.Gureum.han2 carbon=org.youknowone.inputmethod.Gureum.han2` ↔ `com.apple.keylayout.ABC` |

## 원인

`ImeState.Mac()`이 입력 소스 ID에 `"Korean"`이 포함될 때만 한글로 판별했습니다. 구름입력기(Gureum)의 두벌식 입력 소스 ID는 `org.youknowone.inputmethod.Gureum.han2`여서 `"Korean"`이 들어 있지 않아 한글 상태에서도 항상 `false`(`A`)로 판별됐습니다.

## 조치

- `editor/desktop/ImeIndicator.cs`
  - `IsMacKoreanInputSource(idStr)`를 분리해 `Korean`, `Hangul`, `Hangeul` 외에 구름입력기 한글 레이아웃(`Gureum` + `.han`, 예: `.han2`, `.han3*`)도 한글로 판별하도록 수정했습니다. 구름 영문 레이아웃(`.qwerty`, `.system` 등)은 그대로 `A`로 표시됩니다.
  - `CFNotificationCenter`로 `kTISNotifySelectedKeyboardInputSourceChanged` 알림을 구독하고(`carbon ?? appkit` 폴백), 폴링 타이머 우선순위를 `Normal`로 상향했으며 `GotFocus`/`LostFocus`/`KeyUp`/`TextInput` 갱신과 `VisualLinesValid` 가드, 한글 폰트·여백 정렬을 보완했습니다.
  - 디버그 로그에 `ImeSource appkit=... carbon=...` 출력을 추가했습니다.
- `editor/desktop/ProbeWindow.axaml.cs`
  - Normal 모드 `OnKeyDown`에서 `CapsLock`과 `Ctrl+Space`는 `e.Handled = true`로 삼키지 않도록 `IsInputSwitch` 예외를 추가했습니다.
  - `ImeIndicator.SourceChanged`를 로그에 연결했습니다.
- `editor/docs/ime.ai.md`
  - macOS 입력 소스 판별 규칙에 구름입력기 및 분산 알림 구독 내용을 반영했습니다.

## 플랫폼 영향

- **Windows**: `ImeState.Windows(hwnd)`(`imm32.dll` `ImmGetContext` / `ImmGetConversionStatus`)는 전혀 변경하지 않아 기존과 동일하게 동작합니다. (`IsMacKoreanInputSource`와 `CFNotificationCenter` 구독은 `OperatingSystem.IsMacOS()` 경로에서만 호출됩니다.)
- 공통 개선(`DispatcherPriority.Normal`, `VisualLinesValid` 가드, 배지 폰트/정렬, Normal 모드 `CapsLock`/`Ctrl+Space` 통과)은 양쪽 OS에 적용됩니다.

## 남은 제약

- macOS 구름입력기(`.han2`) + `Ctrl+Space` 전환에서 정상 동작을 확인했습니다.
- Windows 런타임은 이 세션에서 확인하지 못했습니다.

## 교훈

외부 입력기(IME) ID 규칙을 추측해 조건을 고치기 전에 실제 런타임이 돌려주는 소스 ID부터 로그로 확인해야 합니다. `appkit`/`carbon` 값을 한 번 출력하자마자 즉시 원인이 드러났습니다.
