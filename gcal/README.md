# Google 캘린더 · 메일 · 할 일 데스크톱 샘플

Google Calendar(이번 주 일정), Gmail(받은편지함 최근 100개, 읽은 메일 포함, 본문 보기), Google Tasks(기본 목록의 할 일)를 보여 주는 Avalonia 샘플입니다. 나중에 `rss/desktop`에 화면 하나로 넣을 생각이라 테마와 단축키 규칙을 그쪽과 맞췄습니다.

요구사항: [rss/docs/requirements.md](../rss/docs/requirements.md) (RSS·Google·Desk 통합, 이 화면은 `G` 번호. 예전 기록은 [docs/requirements_archive.md](docs/requirements_archive.md))

## 처음 한 번 준비

1. [Google Cloud 콘솔](https://console.cloud.google.com/)에서 프로젝트를 만듭니다. 결제 계정은 필요 없습니다.
2. **API 및 서비스 → 라이브러리**에서 `Google Calendar API`, `Gmail API`, `Google Tasks API`를 사용 설정합니다.
3. **OAuth 동의 화면**: 사용자 유형은 외부, 본인 계정을 테스트 사용자로 추가합니다. 테스트 상태에서는 토큰이 7일마다 만료되므로, 계속 쓸 거면 **앱 게시**로 프로덕션으로 바꿉니다(검증 없이도 본인은 경고 화면을 넘겨 쓸 수 있습니다).
4. **사용자 인증 정보 → OAuth 클라이언트 ID 만들기 → 데스크톱 앱**을 만들고 JSON을 받아 `gcal/desktop/client_secret.json`으로 저장합니다. 직접 쓸 때는 `client_secret.json.example`을 복사해 `client_id`, `client_secret`만 채웁니다. `.gitignore`의 `client_secret*.json`에 걸려 커밋되지 않습니다.

## 실행

```
dotnet run --project gcal/desktop
```

처음 실행하면 브라우저가 열려 권한을 묻습니다. 허용하면 토큰이 `%LOCALAPPDATA%\gcal-desktop\token\`(macOS는 `~/Library/Application Support/gcal-desktop/token/`)에 저장되어 다음부터는 바로 열립니다. 토큰이 만료되거나 철회되면 자동으로 기존 토큰을 비우고 브라우저 재로그인을 띄우며, 다른 계정으로 바꾸려면 이 폴더를 직접 지웁니다.

권한 범위: 캘린더는 읽기 전용(`calendar.readonly`), 할 일은 읽기·쓰기(`tasks`), 메일은 읽음 표시·휴지통 이동(`gmail.modify`). 메일 삭제는 휴지통으로 옮기는 것이고 30일 뒤 Gmail이 비웁니다.

## 배경 색 조정

상단 팔레트 버튼을 누르면 바탕색과 두 번짐(기본은 좌상단·우하단)의 색, 범위, 시작 위치(가로·세로)를 바로 바꿀 수 있습니다. 색의 투명도(Alpha)가 진하기입니다. 라이트·다크 테마별로 `%LOCALAPPDATA%\gcal-desktop\backdrop.json`에 저장되고, **기본값**을 누르면 `desktop/MainWindow.axaml`에 적힌 색으로 돌아갑니다.

## 단축키

`1` 일정·할 일 · `2` 메일 · `j`/`k` 이동 · `J`/`K` 선택 범위 넓히기 · `h`/`l` 일정·할 일 목록 오가기(두 목록의 선택은 함께 유지, `Esc`로 둘 다 해제) · `m` 읽음 전환 · `d` 휴지통 · `yb` 본문 복사 · `gx` 메일은 Gmail 웹에서 열기(더블클릭도 같음), 일정·할 일은 고른 항목 제목의 링크 열기(URL이나 마크다운 `[글](URL)`) · `x` 할 일 완료 · `a` 할 일 입력칸으로 · `r` 새로고침 · `?`/`F1` 단축키 안내 열기·닫기(`Esc` 닫기, 새로고침 옆 키보드 버튼도 같음). 마우스는 Shift·Ctrl+클릭으로 여러 개를 고릅니다. `m`/`d`/`x`는 고른 항목 전부에 적용됩니다. 입력칸에서 `Enter`는 추가, `Esc`는 빠져나오기입니다.

## rss/desktop에 넣을 때

`rss/desk`이 지금 합친 결과입니다(`dotnet run --project rss/desk`). 아래는 `rss/desktop`에 바로 넣을 때의 정리입니다.

- `GoogleApi.cs`, `GooglePage.axaml(.cs)`, `client_secret.json`을 `rss/desktop`으로 옮기고 네임스페이스만 바꿉니다. 색과 스타일은 `rss/desktop`의 테마 토큰(`Ink`, `Muted`, `Line`, `ListBg` …)을 그대로 씁니다.
- `MainWindow.OnShortcut`에서 이 화면이 보일 때 `GooglePage.HandleKey(key)`로 키를 넘깁니다. 두 카테고리는 rss의 보기 버튼에 맞춰 `GooglePage.ShowCategory(mail)`로 바꿉니다.
- 배경(`BackdropBase`, `GlowWarm`, `GlowCool`)은 샘플 창에만 있습니다. rss에서는 날씨 배경이 그 자리를 대신합니다.
- 패키지 `Google.Apis.Calendar.v3`, `Google.Apis.Tasks.v1`, `Google.Apis.Gmail.v1`를 추가합니다. `Backdrop.cs`와 ColorPicker 패키지는 샘플 창 전용이라 옮기지 않습니다.
- 메일 열기는 `GooglePage.OpenLink`를 비워 두면 기본 브라우저로 엽니다. rss에서는 rss의 `OpenLink`(고른 브라우저 프로필)를 넣습니다.
