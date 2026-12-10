# rss/desktop-google

`rss/desktop`에 `gcal/desktop`의 Google 화면(일정·할 일·메일)을 붙인 빌드입니다. `rss/desktop`은 건드리지 않습니다.

```
dotnet run --project rss/desktop-google
```

- 상단 `Google` 버튼이나 `G`로 읽기 화면과 Google 화면을 바꿉니다. Google 화면이 보이는 동안 키는 전부 그 화면으로 갑니다(단축키는 `?`/`F1`).
- 로그인은 Google 화면을 처음 열 때 합니다. `client_secret.json`과 토큰은 `gcal/desktop`과 같이 씁니다([gcal/README.md](../../gcal/README.md)).
- 소스는 `rss/desktop`과 `gcal/desktop`을 링크해서 빌드합니다. 복사본은 `MainWindow.axaml`, `MainWindow.Keys.cs` 두 개뿐이라, `rss/desktop`에서 이 두 파일이 바뀌면 다시 복사하고 표시된 부분(`GoogleToggle`, `GoogleHost`/`ReadingArea`, `GoogleShortcut`)을 다시 넣습니다.
