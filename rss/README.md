# RSS 리더

셀프호스트 RSS 서버(C#/.NET 11)와 웹앱(Vue PWA), 데스크톱 앱(Avalonia), 학습용 nvim 샘플 플러그인입니다. 설계는 [docs/plan.md](docs/plan.md)에 있습니다.

## 서버 + 웹앱 실행

```sh
cd rss/web && npm ci && npm run build
cd ../server && dotnet publish src -c Release -o out
RSS_TOKEN=<토큰> RSS_WEB_DIR=../web/dist ./out/rss-server
```

- 브라우저에서 http://127.0.0.1:8080 을 열고 설정 화면에 토큰을 입력합니다.
- 설정 항목은 [docs/config.md](docs/config.md)에 있습니다.
- 구독 목록 OPML이 필요하면 서버에서 내보냅니다: `curl -H "Authorization: Bearer <토큰>" http://127.0.0.1:8080/api/v1/opml -o subscriptions.opml`. 가져오기는 같은 주소에 `--data-binary @파일.opml`로 POST 합니다(이미 있는 피드는 건너뜁니다).

## PC 간 동기화 (GitHub)

구독 목록과 읽음·즐겨찾기를 이 저장소의 파일로 주고받습니다. 서버는 git을 실행하지 않습니다. 평소 작업하는 checkout 안의 폴더를 `RSS_SYNC_DIR`로 지정하고, 커밋·pull·push는 원할 때 직접 `main`에서 합니다. 글 본문은 각 서버가 피드에서 다시 받습니다.

수동 동기화 한 번(각 PC에서, Git Bash 또는 macOS 셸):

```bash
./rss/sync.sh   # git pull → server --sync(다른 PC 파일을 DB에 합치고 내 파일을 다시 씀) → rss/state 커밋
git push        # 다른 PC로 넘길 때 직접
```

- `dotnet run --project server/src -- --sync`는 웹 서버를 띄우지 않고 동기화만 한 번 하고 끝냅니다. `RSS_SYNC_DIR`가 없으면 이 저장소의 `rss/` 폴더를 씁니다. 서버가 떠 있으면 빌드 출력이 잠겨 있으니 `--no-build`를 붙입니다(`sync.sh`는 자동).
- 토큰과 DB 경로는 `sync.sh` 안에 적혀 있습니다(개인용이라 일부러 저장소에 둡니다). 환경 변수로 덮어쓸 수 있습니다.
- 프로필: `./rss/sync.sh work`처럼 이름을 주면 그 프로필만 동기화합니다(DB `server/src/rss-work.db`, 파일 `state/work/`). 서버도 `RSS_PROFILE=work`로 띄우면 같은 DB를 씁니다. 이름 없이 실행하면 기본 프로필(`rss.db`, `state/`)입니다. 프로필끼리는 서로의 파일을 합치지 않습니다.
- PowerShell에서는 그냥 `bash`가 WSL일 수 있으니 Git Bash를 직접 지정합니다: `& "C:/Program Files/Git/bin/bash.exe" rss/sync.sh [프로필]`

서버를 계속 띄워 두며 자동으로 합치려면 `RSS_SYNC_DIR`를 주고 실행합니다(10분마다, 종료 시 한 번 더). git은 이때도 직접 합니다.

```bash
dotnet run --project server/src
```

- `RSS_TOKEN`은 `server/src/Properties/launchSettings.json`에서 읽습니다(`dotnet run`일 때만). `RSS_SYNC_DIR`를 주지 않으면 실행 파일 위쪽에서 `sync.sh`가 있는 폴더(이 `rss/`)를 찾아 씁니다.

- 파일: `state/<머신>.json`은 이 PC의 스냅샷입니다. PC마다 자기 파일만 쓰므로 pull이 충돌하지 않습니다. 다른 리더로 옮길 OPML은 위의 내보내기로 받습니다.
- 머신 이름은 `RSS_SYNC_MACHINE`(기본: OS 머신 이름을 소문자로, `[a-z0-9_-]` 밖의 문자는 `-`로)입니다.
- 10분(`RSS_SYNC_INTERVAL`)마다, 그리고 서버 종료 시 한 번 더 합치고 파일을 씁니다. 커밋 전에 서버를 끄면 파일이 최신입니다.
- 구독·폴더 변경, 삭제, 읽음·즐겨찾기마다 변경 시각이 있고 가장 최근 변경이 이깁니다. 삭제·폴더 이동·안 읽음·즐겨찾기 해제도 다른 PC로 퍼지며, 삭제보다 나중에 다시 구독하면 구독이 이깁니다.
- 읽음 기록은 읽은 지 6시간(`RSS_SYNC_READ_TTL`, 기본 6h) 뒤 파일에서 빠집니다(DB의 읽음 표시는 남습니다). 즐겨찾기는 만료되지 않고, 링크·제목·작성자·발행 시각·이미지까지 함께 써서 다른 PC가 그 글을 받은 적이 없어도 만들어 둡니다(같은 피드를 구독 중일 때). 본문은 열 때 원문에서 가져옵니다. 피드를 지우면 그 피드의 즐겨찾기 글도 지워집니다.
- 피드마다 "읽은 글 중 가장 최근 발행 시각"(`readUntil`)도 함께 씁니다. 다른 PC는 그 시각 이전에 발행된 글 중 자기가 한 번도 읽음·안 읽음을 바꾸지 않은 글을 읽음으로 바꿉니다. 그래서 6시간이 지나도 읽은 범위는 넘어갑니다. 최신 글 하나만 읽어도 그보다 오래된 글은 다른 PC에서 모두 읽음이 됩니다. 삭제 기록은 30일(`RSS_SYNC_DELETE_TTL`, 기본 720h) 동안 보관합니다.
- 각 PC의 벽시계로 판정하므로 PC 간 시계가 크게 어긋나면 엉뚱한 쪽이 이길 수 있습니다.

## 폰에서 접속 (Tailscale)

```sh
tailscale serve --bg 8080
```

폰에서 `https://<mac 이름>.<tailnet>.ts.net`을 열고 홈 화면에 추가합니다.

## 데스크톱 (Avalonia)

```sh
cd rss/desktop && dotnet run
```

- 위쪽 칸에 서버 주소와 토큰을 넣고 연결합니다. 처음 실행할 때는 환경 변수 `RSS_URL`·`RSS_TOKEN`을 기본값으로 씁니다.
- 프로필: ⚙ → 프로필에서 고르고 "프로필 변경"을 누르면 그 프로필의 서버 주소·토큰으로 다시 연결합니다. 처음에는 "기본"(지금 연결)과 "work"(`http://127.0.0.1:8081`)가 있습니다. "+ 추가"는 아래 서버 주소·토큰으로 새 프로필을 만듭니다. 프로필마다 서버를 따로 띄웁니다: `RSS_PROFILE=work RSS_ADDR=127.0.0.1:8081 RSS_TOKEN=<토큰> dotnet run --project server/src`
- 연결 정보는 `%APPDATA%/rss-desktop/settings.json`(macOS는 `~/.config/rss-desktop/`)에 평문으로 저장합니다.
- 본문은 HTML을 일반 텍스트로 바꿔 보여 줍니다. 이미지나 표는 원문 열기로 봅니다.
- 대분류 Finance(Videos 옆)의 "전체"는 WTI·브렌트유·원/달러·원/100엔·나스닥의 종가 차트입니다. 위쪽에서 일봉/주봉과 범위(1주일~10년)를 고릅니다(Yahoo Finance, 데스크톱이 직접 받고 저장하지 않음). 종목은 `desktop/Markets.cs`의 `Symbols`에서 바꿉니다. 증권 뉴스 피드를 `Finance` 폴더로 옮기면 이 대분류 아래에 보입니다.
- 단축키(nvim 샘플과 같은 키, 글 목록의 선택 항목 기준): `s` 즐겨찾기, `m` 읽음 전환, `gx` 링크 열기, `j`/`k` 본문 스크롤(그리드에서는 글 이동), `J`/`K` 다음/이전 글, `]p` 더 보기, `r` 새로고침, `?` 도움말. 입력칸에 커서가 있을 때는 동작하지 않습니다.
- Claude(`claude -p`, sonnet, mytools와 같은 프롬프트): `S` 요약, `t` 번역. ⚙ 설정의 "요약 · 번역 · 질문 AI"에서 Antigravity(`agy`)로 바꿀 수 있습니다(도구를 끌 수 없어 위험이 남습니다, `docs/features/ai-agent.md`). 결과는 본문 오른쪽 칸에 나오고 `Esc`로 닫습니다. 만든 결과는 `%LOCALAPPDATA%/rss-desktop/summaries/`(기본 프로필) 또는 그 아래 `<프로필>/`에 저장하고, 만든 지 5일이 지난 결과는 앱을 켤 때 지웁니다.
- 복사: `yy` 링크, `ym` 마크다운 링크(`[제목](주소)`), `yb` 본문, `ys` 요약문, `yt` 번역문.
- `f` 문장 골라 선택(hop.nvim처럼): 화면에 보이는 본문 문장마다 노란 라벨이 뜨고, 라벨 글자를 누르면 그 문장을 선택하고 클립보드에 복사합니다. `Esc`나 스크롤로 취소합니다.

## nvim (학습용 샘플)

```lua
-- lazy.nvim 예시
-- lazy는 저장소 루트만 불러오므로 하위 폴더를 runtimepath에 직접 추가합니다.
{ "wlsvy/PersonalToolsWithAI", name = "rss_sample", config = function(plugin)
  local dir = plugin.dir .. "/rss/nvim-sample"
  vim.opt.rtp:append(dir)
  vim.cmd.source(dir .. "/plugin/rss_sample.lua")
  require("rss_sample").setup({ url = "http://127.0.0.1:8080", token = vim.env.RSS_TOKEN })
end }
```

명령은 `:RssSample`, `:RssSampleUnread`, `:RssSampleAdd <url>`, `:RssSampleRefresh [id]`입니다. 본문 변환에는 pandoc을 쓰고, 없으면 태그만 제거합니다.

## 개발

```sh
cd rss/server && dotnet test tests
cd rss/web && npm test && npm run typecheck
cd rss/web && npm run dev   # /api는 RSS_DEV_SERVER(기본 127.0.0.1:8080)로 프록시합니다
nvim --headless -u NONE --cmd "set rtp+=rss/nvim-sample" -l rss/nvim-sample/tests/render_test.lua
```

## 보안 메모

- 피드 본문 HTML은 서버가 저장할 때 정리합니다(HtmlSanitizer). 웹앱은 CSP로 한 번 더 막습니다.
- RSS가 없는 목록 페이지(현재 한경 `/premium9/...`, `/mr`, DART 회사별 공시 검색, MTN 기자 페이지 `news.mtn.co.kr/reporter/<이름>`, 한국천문연구원 월별천문현상 `astro.kasi.re.kr/kor/life/pageView/7`, 정책브리핑 정책뉴스 `www.korea.kr/news/policyNewsList.do`)는 그 주소를 그대로 구독하면 서버가 HTML 목록을 피드로 바꿉니다. 사이트를 더하려면 `server/src/HtmlList.cs`의 `Sites`에 규칙(호스트, 경로, CSS 선택자)을 한 줄 넣습니다.
- 글 링크는 http/https만 남기고, 내부망 주소(127.0.0.1, 192.168.x, 169.254.x, Tailscale 100.x 등)의 피드는 기본으로 가져오지 않습니다. 로컬 RSSHub 같은 내부 피드를 쓰려면 `RSS_ALLOW_PRIVATE_FETCH=1`을 설정합니다. 차단 모드에서는 `HTTPS_PROXY` 같은 프록시 설정을 무시합니다.
- 웹앱 CSP는 `index.html`의 meta 태그로만 적용합니다(HTTP 헤더는 보내지 않습니다).
- 토큰은 웹앱의 localStorage에 저장됩니다.
