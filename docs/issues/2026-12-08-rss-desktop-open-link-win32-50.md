# RSS 데스크톱에서 링크 열기가 "지원되지 않는 요청입니다"로 실패함

- 날짜: 2026-12-08
- 대상: `rss/desktop`(Avalonia 12.2, .NET 11), Windows 11, 링크 열기 설정 Edge `Profile 1`

## 증상

"↗ 링크 열기"를 누르면 브라우저가 열리지 않고 상태 표시줄에 `오류: 지원되지 않는 요청입니다.`가 나왔습니다. 앱은 Git Bash 터미널에서 `dotnet run --project rss/desktop/`으로 실행한 상태였습니다.

## 디버깅 과정

| 단계 | 가설 | 확인 방법 | 결과 |
|---|---|---|---|
| 1 | 설정한 Edge 경로나 프로필이 없습니다. | `settings.json`, `msedge.exe` 경로, Edge `Local State`의 프로필 목록을 확인했습니다. | 모두 있어 이 가설은 틀렸습니다. |
| 2 | 글 링크가 http(s)가 아니어서 기본 브라우저 대체 경로(`Launcher.LaunchUriAsync`)로 갑니다. | DB의 `entries.url` scheme을 집계했습니다. | 모두 http(s)였습니다. |
| 3 | 같은 `Process.Start` 호출이 이 PC에서 실패합니다. | 콘솔 프로그램과 리플렉션으로 `Browsers.TryOpen`을 직접 호출했습니다. | 정상으로 열려 재현되지 않았습니다. |
| 4 | 메시지에 `An error occurred trying to start process` 접두어가 없으니 셸 실행 경로입니다. | 예외 형식을 비교했습니다. | 틀린 추론이었습니다. 아래 5단계에서 `CreateProcess` 경로로 밝혀졌습니다. |
| 5 | 메시지만으로는 위치를 알 수 없습니다. | `Run`의 오류를 상태 표시줄 툴팁에 `e.ToString()`으로 띄웠습니다. | `Win32Exception (50)`, `ProcessUtils.DuplicateAsInheritableIfNeeded` ← `SafeProcessHandle.StartCore` ← `Browsers.TryOpen`이었습니다. |

## 원인

`UseShellExecute = false`인 `Process.Start`는 부모의 표준 입출력 핸들을 자식이 상속할 수 있게 복제합니다(.NET 11의 `DuplicateAsInheritableIfNeeded`). GUI 앱(`WinExe`)을 Git Bash 터미널에서 실행하면 이 핸들이 복제할 수 없는 값이 되어 `ERROR_NOT_SUPPORTED`(50)가 납니다. 3단계는 콘솔 프로그램이라 핸들이 정상이어서 재현되지 않았습니다.

## 조치

- `rss/desktop/Browsers.cs`의 `TryOpen`을 `UseShellExecute = true`로 바꿨습니다. 셸 실행은 표준 핸들을 넘기지 않습니다. `--profile-directory` 인자는 `ArgumentList`로 그대로 전달됩니다.
- `rss/desktop/MainWindow.axaml.cs`의 `Run`은 오류가 나면 상태 표시줄 툴팁에 예외 종류와 스택을 보여 줍니다.
- `Summarizer`의 `claude` 실행은 표준 입출력을 모두 리다이렉트하므로 해당하지 않습니다.

## 남은 제약

- 수정한 빌드를 앱 밖에서 호출했을 때 정상으로 열리는 것까지 확인했습니다. Git Bash에서 실행한 앱 안에서 다시 확인하는 일은 남아 있습니다.

## 교훈

GUI 앱의 `Win32Exception` 메시지만으로는 어느 경로에서 실패했는지 판단하기 어렵습니다. 메시지 형식으로 경로를 추측하지 말고 스택부터 확인합니다. 콘솔 프로그램으로 재현하면 표준 핸들 상태가 달라 GUI 앱의 실패가 재현되지 않을 수 있습니다.
