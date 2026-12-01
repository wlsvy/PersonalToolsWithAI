# RSS 리더

셀프호스트 RSS 서버(C#/.NET 10)와 웹앱(Vue PWA), 데스크톱 앱(Avalonia), 학습용 nvim 샘플 플러그인입니다. 설계는 [docs/plan.md](docs/plan.md)에 있습니다.

## 서버 + 웹앱 실행

```sh
cd rss/web && npm ci && npm run build
cd ../server && dotnet publish src -c Release -o out
RSS_TOKEN=<토큰> RSS_WEB_DIR=../web/dist ./out/rss-server
```

- 브라우저에서 http://127.0.0.1:8080 을 열고 설정 화면에 토큰을 입력합니다.
- 설정 항목은 [docs/config.md](docs/config.md)에 있습니다.
- 구독 목록은 [feeds.opml](feeds.opml)에 둡니다. 가져오기: `curl -H "Authorization: Bearer <토큰>" --data-binary @rss/feeds.opml http://127.0.0.1:8080/api/v1/opml` (이미 있는 피드는 건너뜁니다)

## PC 간 동기화 (GitHub)

구독 목록(`feeds.opml`)과 읽음·즐겨찾기(`state.json`, 피드 URL별 guid 목록)를 이 저장소로 주고받습니다. 글 본문은 각 서버가 피드에서 다시 받습니다.

```bash
git clone https://github.com/wlsvy/PersonalToolsWithAI.git ~/rss-sync   # 동기화 전용 clone (평소 작업하는 사본 말고)
RSS_SYNC_DIR=~/rss-sync/rss RSS_TOKEN=<토큰> dotnet run --project server/src
```

- 10분(`RSS_SYNC_INTERVAL`)마다 fetch → 원격 상태로 맞춘 뒤 DB와 합치고 → 바뀐 게 있으면 `Sync RSS state`로 커밋·push 합니다.
- 합집합 병합: 구독 추가·읽음·즐겨찾기만 다른 PC로 퍼집니다. 피드 삭제, 안 읽음으로 되돌리기, 즐겨찾기 해제는 그 PC에만 남습니다.
- 동기화 폴더에 sync가 만들지 않은 변경·커밋이 있으면 건드리지 않고 오류를 남깁니다.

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
- 연결 정보는 `%APPDATA%/rss-desktop/settings.json`(macOS는 `~/.config/rss-desktop/`)에 평문으로 저장합니다.
- 본문은 HTML을 일반 텍스트로 바꿔 보여 줍니다. 이미지나 표는 원문 열기로 봅니다.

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
- 글 링크는 http/https만 남기고, 내부망 주소(127.0.0.1, 192.168.x, 169.254.x, Tailscale 100.x 등)의 피드는 기본으로 가져오지 않습니다. 로컬 RSSHub 같은 내부 피드를 쓰려면 `RSS_ALLOW_PRIVATE_FETCH=1`을 설정합니다. 차단 모드에서는 `HTTPS_PROXY` 같은 프록시 설정을 무시합니다.
- 웹앱 CSP는 `index.html`의 meta 태그로만 적용합니다(HTTP 헤더는 보내지 않습니다).
- 토큰은 웹앱의 localStorage에 저장됩니다.
