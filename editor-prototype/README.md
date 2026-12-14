# editor-prototype

`editor/`의 기초 구현을 확인한 시점(2026-12-14, 커밋 `0633cc8`)에 그대로 복사해 둔 프로토타입이에요. IME 프로브, vim 최소 기능, hop, 명령어 팔레트까지 들어 있어요. 이 폴더는 더 고치지 않고, 이후 개발은 `editor/`에서 해요.

문서(`docs/`) 안의 경로는 복사 전 그대로 `editor/...`로 적혀 있어요. 이 폴더에서는 `editor-prototype/...`로 바꿔 읽으면 돼요.

## 실행
macOS와 Windows 모두 같은 명령으로 실행해요(.NET 11 SDK가 필요해요).

```
dotnet run --project editor-prototype/desktop
dotnet run --project editor-prototype/core.tests
```

## 사용법
- 처음에는 NORMAL 모드예요. 쓸 수 있는 vim 키와 hop(`<Space>W` 등)은 [docs/vim.md](docs/vim.md)에 있어요. `Esc`나 `Ctrl+[`를 누르면 NORMAL 모드로 돌아와요.
- `Ctrl+Shift+P`(macOS는 `Cmd+Shift+P`)로 명령어 팔레트를 열어요. 디버그 로그 창을 열고 닫을 수 있어요.
- 기본 전략은 `PhysicalImeReset`이에요. `F2`를 누르면 키를 읽는 전략이 `Symbol` → `Physical` → `PhysicalImeOff` → `PhysicalImeReset` 순서로 바뀌어요. 아래 상태줄에 현재 모드, 전략, IME 상태가 보여요. 커서 오른쪽의 작은 `한` / `A`는 지금 입력기가 한글인지 영문인지 알려 줘요.
- 오른쪽 로그에는 `KeyDown`, `TextInput`, `DocChange`(문서에 실제로 들어간 글자)가 순서대로 쌓여요. **로그 복사** 버튼으로 복사해서 [docs/ime-results.md](docs/ime-results.md)에 붙여 넣으면 돼요.
- 확인할 항목은 [docs/ime.md](docs/ime.md)의 체크리스트예요.

## 알려진 한계
- AvaloniaEdit은 한글 조합 중인 글자(preedit)를 그리지 않아요. 그래서 IME 클라이언트를 교체해서 조합 중인 글자를 밑줄로 직접 그려요. 조합 중인 글자는 로그에 `Preedit`로 찍혀요. macOS에서는 동작을 확인했고, Windows에서는 아직 확인하지 못했어요.

진행 상황은 [docs/progress.md](docs/progress.md)에 정리돼 있어요.
