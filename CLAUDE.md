# PersonalToolsWithAI

## Git
- 기능 브랜치를 만들지 않고 `main`에서 바로 커밋합니다. 개인 저장소라 브랜치를 나눌 이유가 없습니다.
- 사용자가 명시적으로 요청할 때만 브랜치를 만듭니다.

## macOS·Windows 호환
- 사용자는 같은 저장소를 macOS와 Windows에서 함께 씁니다. 데스크톱 앱(`rss/desktop`, `rss/desk`, `gcal/desktop`)과 스크립트를 고치면 다른 OS에서 깨지거나 동작이 바뀌지 않는지 매번 점검하고, 점검 결과를 답변에 적습니다.
- OS 전용 코드는 `OperatingSystem.IsMacOS()`/`IsWindows()`나 XAML `OnPlatform`으로 감쌉니다. P/Invoke는 해당 OS에서만 호출되게 합니다.
- 경로는 `Path.Combine`과 `Environment.GetFolderPath`로 만들고, 구분자나 사용자 폴더를 하드코딩하지 않습니다.
- 한쪽 OS에서만 확인했다면 다른 OS는 확인하지 못했다고 밝힙니다.
