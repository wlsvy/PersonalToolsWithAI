# rss/desk — Desk

RSS 클라이언트(`rss/desktop`)에 `gcal/desktop`의 Google 화면(일정·할 일·메일)을 붙인 빌드입니다. `rss/desktop`은 건드리지 않습니다.

```
dotnet run --project rss/desk
```

- 상단 탭 `RSS` · `일정 · 할 일` · `메일`로 화면을 바꿉니다. `Ctrl+Tab` 다음, `Ctrl+Shift+Tab` 이전(입력칸에서도 동작). Google 화면이 보이는 동안 다른 키는 전부 그 화면으로 갑니다(단축키는 `?`/`F1`).
- RSS 탭은 날씨 배경, 일정·할 일·메일 탭은 아크릴 배경입니다. 아크릴 배경은 Google 화면의 팔레트 버튼으로 조정하고, 값은 gcal 샘플과 같이 씁니다.
- 단축키 안내는 `?`/`F1`(좌상단 아이콘 메뉴의 "단축키"도 같음). 설정도 이 아이콘 메뉴에서 엽니다.
- 로그인은 Google 화면을 처음 열 때 합니다. `client_secret.json`과 토큰은 `gcal/desktop`과 같이 씁니다([gcal/README.md](../../gcal/README.md)).
- 소스는 `rss/desktop`과 `gcal/desktop`을 링크해서 빌드합니다. 복사본은 `MainWindow.axaml`, `MainWindow.Keys.cs` 두 개뿐이라, `rss/desktop`에서 이 두 파일이 바뀌면 다시 복사하고 표시된 부분(`TabRss`/`TabCalendar`/`TabMail`, `GoogleHost`/`ReadingArea`, `AcrylicLayers`, `RssGuide`, `BackdropCard`, 배경 테마 값, `GoogleShortcut`)을 다시 넣습니다.
- 요구사항: [rss/docs/requirements.md](../docs/requirements.md) (통합, Desk는 `D` 번호. 예전 기록은 [docs/requirements_archive.md](docs/requirements_archive.md))
