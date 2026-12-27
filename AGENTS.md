# PersonalToolsWithAI

## Git
- 기능 브랜치를 만들지 않고 `main`에서 바로 커밋합니다. 개인 저장소라 브랜치를 나눌 이유가 없습니다.
- 사용자가 명시적으로 요청할 때만 브랜치를 만듭니다.

## .NET (macOS)
- macOS(샌드박스 환경 포함)에서 `dotnet` 명령(`build`, `run`, `test`, `restore` 등)을 실행할 때는 항상 `NUGET_PACKAGES=/Users/jinpyo/.nuget/packages`와 `--no-restore`를 함께 지정합니다. (Windows에서는 문제없어 해당하지 않습니다.)
- 복원이 필요할 때는 `NUGET_PACKAGES=/Users/jinpyo/.nuget/packages dotnet restore <project> --source /Users/jinpyo/.nuget/packages`로 오프라인 복원합니다.
- 이 옵션을 빠뜨려 샌드박스에서 복원이 실패하면 `obj/project.nuget.cache`에 `NU1301` 실패가 캐시되고 `obj/project.assets.json`이 비워져, 이후 사용자 일반 터미널의 `dotnet run`까지 캐시된 `NU1301`을 그대로 재생합니다.
