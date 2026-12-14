# editor

Avalonia로 만드는 vim 스타일 에디터예요. 계획은 [docs/plan.md](docs/plan.md)에 있어요.

지금은 **1단계 IME 프로브**까지 만들었어요. 한글 입력기가 켜진 상태에서 vim 키가 어떻게 들어오는지 macOS와 Windows에서 확인하는 용도예요.

## 실행
macOS와 Windows 모두 같은 명령으로 실행해요(.NET 11 SDK가 필요해요).

```
dotnet run --project editor/desktop
dotnet run --project editor/core.tests
```

## 프로브 사용법
- 처음에는 NORMAL 모드예요. `h j k l`로 이동하고, `i`를 누르면 INSERT 모드로 들어가요. `Esc`나 `Ctrl+[`를 누르면 NORMAL 모드로 돌아와요.
- `F2`를 누르면 키를 읽는 전략이 `Symbol` → `Physical` → `PhysicalImeOff` → `PhysicalImeReset` 순서로 바뀌어요. 아래 상태줄에 현재 모드, 전략, IME 상태가 보여요. 커서 오른쪽의 작은 `한` / `A`는 지금 입력기가 한글인지 영문인지 알려 줘요.
- 오른쪽 로그에는 `KeyDown`, `TextInput`, `DocChange`(문서에 실제로 들어간 글자)가 순서대로 쌓여요. **로그 복사** 버튼으로 복사해서 [docs/ime-results.md](docs/ime-results.md)에 붙여 넣으면 돼요.
- 확인할 항목은 [docs/ime.md](docs/ime.md)의 체크리스트예요.

## 알려진 한계
- AvaloniaEdit은 한글 조합 중인 글자(preedit)를 그리지 않아요. 그래서 IME 클라이언트를 교체해서 조합 중인 글자를 밑줄로 직접 그려요. 조합 중인 글자는 로그에 `Preedit`로 찍혀요. macOS에서는 동작을 확인했고, Windows에서는 아직 확인하지 못했어요.

진행 상황은 [docs/progress.md](docs/progress.md)에 정리돼 있어요.
