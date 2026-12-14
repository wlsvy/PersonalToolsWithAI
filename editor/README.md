# editor

Avalonia로 만드는 vim 스타일 에디터예요. 계획은 [docs/plan.md](docs/plan.md)에 있어요.

지금은 vim 최소 기능과 **작업 화면**(작업 디렉터리, 파일·버퍼, 왼쪽 버퍼 목록, 도움말)까지 만들었어요. 1단계 IME 프로브의 키 이벤트 로그도 오른쪽 창에 그대로 남아 있어요. 기초 구현 시점의 복사본은 [../editor-prototype](../editor-prototype)에 있어요.

## 실행
macOS와 Windows 모두 같은 명령으로 실행해요(.NET 11 SDK가 필요해요).

```
dotnet run --project editor/desktop
dotnet run --project editor/core.tests
```

## 사용법
- 처음에는 NORMAL 모드예요. 쓸 수 있는 vim 키와 hop(`<Space>W` 등)은 [docs/vim.md](docs/vim.md)에 있어요. `Esc`나 `Ctrl+[`를 누르면 NORMAL 모드로 돌아와요.
- `F1`(normal 모드에서는 `?`도)로 단축키 안내를 띄워요.
- `Ctrl+Shift+P`(macOS는 `Cmd+Shift+P`)로 명령어 팔레트를 열어요. 작업 디렉터리 설정, 파일 열기·새 파일·저장·버퍼 닫기·파일 지우기, 디버그 로그 창 열기/닫기가 있어요.
- `Space ff`로 작업 디렉터리의 파일을, `Space fb`로 열린 버퍼를 퍼지 검색해요(nvim telescope와 같은 키). 팔레트도 한글·영문 이름을 퍼지 검색해요.
- 저장은 `Ctrl+S`(macOS는 `Cmd+S`), 버퍼 이동은 `Ctrl+Tab` / `Ctrl+Shift+Tab`이나 왼쪽 목록 클릭이에요. 버퍼 목록과 로그 창 폭은 칸 사이를 끌어서 바꾸고, 다음 실행에도 유지돼요. 자세한 내용은 [docs/workspace.md](docs/workspace.md)에 있어요.
- 기본 전략은 `PhysicalImeReset`이에요. `F2`를 누르면 키를 읽는 전략이 `Symbol` → `Physical` → `PhysicalImeOff` → `PhysicalImeReset` 순서로 바뀌어요. 현재 전략과 IME 상태는 오른쪽 로그 창 위에 보여요. 커서 오른쪽의 작은 `한` / `A`는 지금 입력기가 한글인지 영문인지 알려 줘요.
- 오른쪽 로그에는 `KeyDown`, `TextInput`, `DocChange`(문서에 실제로 들어간 글자)가 순서대로 쌓여요. **로그 복사** 버튼으로 복사해서 [docs/ime-results.md](docs/ime-results.md)에 붙여 넣으면 돼요.
- 확인할 항목은 [docs/ime.md](docs/ime.md)의 체크리스트예요.

## 알려진 한계
- AvaloniaEdit은 한글 조합 중인 글자(preedit)를 그리지 않아요. 그래서 IME 클라이언트를 교체해서 조합 중인 글자를 밑줄로 직접 그려요. 조합 중인 글자는 로그에 `Preedit`로 찍혀요. macOS에서는 동작을 확인했고, Windows에서는 아직 확인하지 못했어요.

진행 상황은 [docs/progress.md](docs/progress.md)에 정리돼 있어요.
