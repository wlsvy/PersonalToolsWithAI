# Requirements (AI) — RSS · Google · Desk, unified

요약: [requirements.md](requirements.md)

One log for three projects. IDs keep their original numbers with a prefix: **R** = rss server + desktop (from `rss/docs/requirements_archive.ai.md`, session 2026-12-01), **G** = Google page `gcal/` (`gcal/docs/requirements_archive.ai.md`), **D** = Desk `rss/desk/` (`rss/desk/docs/requirements_archive.ai.md`). Cross-references were rewritten to these IDs. The archive files are frozen.

New requests: add here only (human + AI). Desk-level → next D number; changes only to rss desktop/server → next R; only to the Google page (also used by the gcal sample) → next G. Put the row under the matching topic.

## 0. Principles (from the 2026-12-10 back-and-forth; apply to new work up front)

| Rule | Concretely | Came from |
|---|---|---|
| Header = identity + navigation only | Desk header: app icon menu `AppMenuButton` (설정, 단축키), `WeatherChip`, tabs `TabRss`/`TabCalendar`/`TabMail`. Nothing else | D11, D12, D13, D15 |
| Actions sit next to what they act on | refresh beside the view title (`ViewTitle` row; page "이번 주 일정"/"받은편지함"), list toolbars above their list | D9, D12, G28, G16 |
| Rare / configuring actions → settings flyout | feeds (subscribe, manage), server info `ServerLabel`, browser/profile, weather, acrylic colors (`OnSettingsBackdrop`) | D8, D11, D12, D13 |
| One control per function per screen | a hosted page hides what the host already has (`GooglePage.HeaderVisible = false`); one guide entry (icon menu 단축키) that follows the tab | D12, D15 |
| No permanent status line | messages → transient toast; Desk: bottom-right (`ShowToast`), page via `NotifyHost`; errors `Danger`, 8 s | G19, D10 |
| Every function: button + key | nvim-like keys; same key = same meaning across tabs (`Ctrl+Tab`/`Ctrl+Shift+Tab`, `F5`, `r`, `Esc`, `?`/`F1`); tunnel handler before rss rules (`GoogleShortcut`); keys ignored in `TextBox` except Ctrl+Tab/F5 | R30, G20, D3, D5, D9 |
| Guide popup, per tab | `ShortcutGuide` control (`Rows`), `?`/`F1`/icon menu 단축키; host keys prepended (`HostShortcuts`) | G20, D5 |
| Multi-select everywhere lists act | `SelectionMode="Multiple"`, `J`/`K` range, toolbar acts on all selected | G14, R10 |
| Quiet chrome | no column dividers (transparent `GridSplitter`), scrollbars only on `ScrollViewer:pointerover` | G12 |
| Tunable look in-app, persisted | `Backdrop.cs` card (colors with alpha, radius, origin X/Y), per theme variant in `%LOCALAPPDATA%/gcal-desktop/backdrop.json`; "make current the default" = copy saved values into the XAML `ThemeDictionaries` | G21–G23, D6 |
| Icons, not emoji | Material Design `PathIcon` 14–16 px + text label; tabs carry icons | G16, D7 |
| Font | `Pretendard, Malgun Gothic, Segoe UI`, window `FontWeight="Medium"`; emphasis ≥ two steps (SemiBold/Bold); keycaps `D2Coding` | G25 |
| Wording says what it configures | "RSS 서버 연결", "링크를 열 브라우저 · 프로필", tooltip "설정" | D8 |
| Integrate without touching originals | new project links sources (`Compile Include` / `AvaloniaXaml Include` with `Link`), copies only files that must change; shared parts live once (`ShortcutGuide`, `Backdrop.cs` via `#if DESK`) | D1 |
| Heavy work on first open | `GooglePage` created on first Google tab (it signs in on attach) | D1 |
| Log every request | add a row here (human + AI) in the same change; commit only when asked, English imperative, on `main`; never push; never print secrets (`client_secret.json`) | R13, G7 |
| Fewer round trips | batch requests per screen; annotated screenshots; layout sketch before big UI moves; verify visually before handing back (headless screenshots not set up yet) | this session |

## 1. Structure

### RSS server, storage, sync, profiles

#### Core
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| R2 | Go server → C# (.NET) everywhere | done | `server/src/*`, tests `server/tests/*`, docs `server.ai.md` |
| R3 | Simple Avalonia client | done | `desktop/` (Avalonia 12.2, FluentTheme, compiled bindings) |
| R12 | Sync between PCs through GitHub (this repo) | done | `server/src/Sync.cs`, env `RSS_SYNC_DIR`/`RSS_SYNC_INTERVAL` (`config.ai.md`), README "PC 간 동기화" |
| R28 | Sync rules: deletes propagate; folder, read, starred = last writer wins; read records TTL 6 hours; this public repo, `main`, user pushes manually; no app-settings sync | done | migration `0003_sync_clock.sql` (`feeds.updated_at`, `entries.read_at`/`starred_at` in Unix ms, `feed_tombstones`); `IStore.Export/Merge/PruneTombstones`; `Sync.cs` has no git — writes `state/<machine>.json` (own file only) in `RSS_SYNC_DIR`, merges all other machines' files every `RSS_SYNC_INTERVAL` and on shutdown; env `RSS_SYNC_MACHINE`, `RSS_SYNC_READ_TTL` (6h), `RSS_SYNC_DELETE_TTL` (720h); tests `SyncTests` |
| R41 | Separate sync by profile name (token stays auth only; user agreed tokens shouldn't identify profiles) | done | env `RSS_PROFILE` (`Config.Profile`, `[a-z0-9_-]+`): default DB `./rss-<profile>.db`, sync dir `state/<profile>/` (`Sync.RunOnce`); `sync.sh [profile]` sets it, DB `server/src/rss-<profile>.db`, commit message tagged. Test `ProfilesDoNotSeeEachOther`. Desktop switcher: R42 |

#### Detail
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| R32 | Sync a per-feed read watermark: newest published time among read entries | done | `SyncFeed.ReadUntil` (Unix s, `readUntil` in `state/<machine>.json`; old files default 0), `Store.Export` = `MAX(published) WHERE read = 1`; `Store.Merge` marks `read = 1` where `read = 0 AND read_at = 0 AND published <= readUntil` (`read_at` stays 0, so not re-exported as a mark; explicit local read/unread wins). Test `ReadWatermarkCoversExpiredRecords` |
| R39 | Starred entries survive sync even when the other machine never saw the entry; deleting a feed may delete its starred entries | done | `SyncMark` gains `url,title,author,published,image` (written only for starred marks, omitted when default); `Store.Merge` INSERTs a missing starred entry under the same feed url (`ON CONFLICT DO NOTHING`, only if subscribed there), then flags merge as before; body via `GET /entries/{id}/article`. Feed delete still cascades (user OK). Old files merge unchanged. Test `StarredEntryReachesMachineThatNeverSawIt` |
| R29 | Drop `feeds.opml` — state files are enough | done | sync no longer writes OPML; `rss/feeds.opml` deleted; OPML only via `GET/POST /api/v1/opml` (README) |
| R40 | Token may live in the repo (vibe-coding tool); small script + `dotnet run` switch for a manual sync | done | `server --sync` (Program.cs: one `Sync.RunOnce`, no web host, needs `RSS_SYNC_DIR`); `rss/sync.sh`: `git pull --rebase --autostash` → `--sync` → `git commit -- state` (push left to the user), token/DB path inline, `pwd -W` for Windows paths |
| R43 | Summary cache must not mix profiles; old cache files expire | done | `Summarizer.Profile` (set in `OnConnect`; default profile = cache root, others `summaries/<profile>/`), path fixed at run start; `Summarizer.Prune(5 days)` on app start (write time, all profiles) |

### Google page

| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| G1 | Desktop sample linked to Google Calendar / Tasks ("gcloud CLI?") | done | No gcloud: its default client can't request Calendar/Tasks scopes, so the app signs in with the user's own OAuth "Desktop app" client. `desktop/GoogleApi.cs`: `GoogleWebAuthorizationBroker` + `FileDataStore` in `%LOCALAPPDATA%/gcal-desktop/token`, secret `client_secret.json` in the project folder (gitignored `client_secret*.json`), found by walking up from `AppContext.BaseDirectory` like rss `Summarizer.PromptDir`; scopes `calendar.readonly`, `tasks`. Packages `Google.Apis.Calendar.v3`, `Google.Apis.Tasks.v1` |
| G2 | Under a subdirectory of PersonalToolsWithAI | done | `gcal/` (`desktop/` = `GcalDesktop.csproj`, net11.0, Avalonia 12.2, same as `rss/desktop`) |
| G3 | Integrate into rss desktop later | prepared | UI is one `UserControl` `GooglePage`; `GoogleApi.cs` has no Avalonia types; host forwards keys via `GooglePage.HandleKey(string)`. Steps in `gcal/README.md` "rss/desktop에 넣을 때" |

### Desk

| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| D1 | Merge into the rss client now, in a separate directory | done | `rss/desk/Desk.csproj` links `rss/desktop/*.cs` (minus `MainWindow.Keys.cs`) and gcal `GoogleApi.cs`, `GooglePage.axaml(.cs)`, `ShortcutGuide.axaml(.cs)`, `Backdrop.cs`; defines `DESK`; adds `Avalonia.Controls.ColorPicker` + Google.Apis packages. Copies only `MainWindow.axaml` and `MainWindow.Keys.cs` (calls `GoogleShortcut` first). Page created on first Google tab (it signs in on attach). `GooglePage.OpenLink` ← rss `OpenLink` (chosen browser/profile). `GoogleApi.SecretPath` also checks `<ancestor>/gcal/desktop/client_secret.json`. Copied files drift from rss/desktop: re-copy and re-apply (`TabRss`/`TabCalendar`/`TabMail`, `GoogleHost`/`ReadingArea`, `AcrylicLayers`, `RssGuide`, `BackdropCard`, backdrop theme entries, `GoogleShortcut`) when rss changes. Was G24 (`rss/desktop-google`) |
| D4 | Rename to Desk | done | `rss/desktop-google` → `rss/desk`, `Desk.csproj`, AssemblyName `desk`, title and header `Desk`. Namespace stays `RssDesktop` (shared with the linked rss sources). Was G27 |

## 2. RSS features — feeds and article content

#### Core
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| R34 | Article text when the feed has little/no body (e.g. hankyung); plain text is enough; follow folo.nvim; no og:image | done | server `GET /entries/{id}/article` → `{content}` (`Fetcher.Article`: SSRF-guarded client, HTML only, `RSS_MAX_FEED_BYTES` cap, sanitized, cached in `entries.article`, migration `0004_entry_article.sql`; 502 on fetch failure); `Article.Extract` (AngleSharp): drop script/style/noscript/svg/iframe/nav/header/footer/aside/form, then `[itemprop=articleBody]` → largest `<article>` → `<main>` → `<body>`. Desktop appends it when feed text < 200 chars (`ThinChars`). Tests `ArticleTests` |
| R47 | Custom feeds for list pages without RSS, in C# instead of RSSHub; first: hankyung `/premium9/0102001` (핫스톡), `/mr` (모닝루틴) | done | `server/src/HtmlList.cs`: `Sites` rule = host + path prefixes + CSS selectors (item, link, date); `Fetcher.Fetch` uses `HtmlList.Parse` when `HtmlList.Handles(feed url)`, producing a `SyndicationFeed` (guid = absolute link, dates KST `yyyy.MM.dd[ HH:mm]`, missing date → fetch time, kept on later upserts) so storage/sync are unchanged; no content → body via `GET /entries/{id}/article`. Empty list → `FormatException` shown as the feed error. Tests `HtmlListTests`. Subscribed as feeds 72, 73 (`hankyung`); JTBC 속보 RSS `news-ex.jtbc.co.kr/v1/get/rss/newsflesh` as 74 (`jtbc`). 2026-12-11: DART rule for unlisted corps (companyRSS.xml returns a 'RSS not offered' stub): `dart.fss.or.kr/dsab007/detailSearch.ax?textCrpCik=<8-digit corp code>&maxResults=30` (GET works), feed title from optional `FeedTitle` selector (company cell) since the fragment has no `<title>`; item titles whitespace-collapsed; corp code via POST `/corp/searchExistAll.ax` `textCrpNm=<UTF-8>` |
| R49 | Hankyung article text included page chrome (scrap/login prompts, share, byline, AI 요약) | done | hankyung pages lost `itemprop=articleBody`, so `Article.Extract` fell back to the whole `<article>`. Now tries `BodyMarkers` first: `[itemprop=articleBody], #articletxt, #articleBody, #article-view-content-div, #dic_area` (generic, not a site override). Cleared 57 cached `entries.article` rows for hankyung urls. Test in `ArticleTests` |
| R50 | Mark Hankyung premium (paywalled) articles in the body | done | `Article.Extract`: page has `[class~=paywall], break` (checked before chrome removal) → wraps the extracted teaser with `PaywallTop` ("🔒 유료 기사…") and `PaywallEnd`. Hankyung serves non-subscribers only the paragraphs before `<break>`; full text needs login — not fetched with cookies by design. Cached hankyung bodies cleared again (7). Test in `ArticleTests` |
| R35 | Claude summary per article like mytools (side tab) | done | reader right side tab ✦ 요약 opens a 380px panel beside the article (splitter; stays open across entries; opening summarizes the current entry, switching entries only shows a cached summary or a 만들기 button); `desktop/Summarizer.cs` runs `claude -p --model sonnet --system-prompt <native-host/prompts/summary.md or sites/<host label>.md> --tools "" --no-session-persistence --setting-sources "" --strict-mcp-config` in temp cwd, text on stdin; cached in `%LOCALAPPDATA%/rss-desktop/summaries/<id>.md`; markdown shown as plain text; prompts found by walking up from the app dir |
| R15 | Grouping (categories) | done | nested folder paths, `FeedTree` (`FeedNode.Build`) |

#### Dropped / open
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| R25 | Show full article fetched from the original page (Folo-like) | superseded by R34 (text only, no og:image) | was proposal: server fetches entry url via the SSRF-guarded client, extracts `og:image` + main content, caches on the entry |
| R24 | Add Folo Pictures list feeds (APOD, 1x.com, Magnum) | partly done (2026-12-03): self-hosted RSSHub in WSL Docker (`docs/issues/2026-12-03-wsl-docker-corp-tls.md`), APOD subscribed as `http://localhost:1200/nasa/apod` in `Pictures` (server needs `RSS_ALLOW_PRIVATE_FETCH=1`); 1x.com, Magnum not yet. Before that: | apod.nasa.gov/apod.rss → 301 HTML; 1x.com no feed; magnumphotos.com/feed/ works but no images; Folo uses RSSHub routes (`rsshub://nasa/apod`-style, `rsshub://1x/latest/awarded`, `rsshub://magnumphotos/magazine`), rsshub.app public → 403. Needs self-hosted RSSHub (`RSS_ALLOW_PRIVATE_FETCH=1`) or og:image extraction |
| R1 | deskcat page `https://deskcat.io/MM-기술/DB마이그레이션/` as RSS | dropped by user (2026-12-02) after research: no RSS/webhook/REST, robots `Disallow: /`; would need a client_credentials bridge to the MCP `list_tasks` (fields unverified) | – |
| R18 | Poll non-RSS sites like feeds; sample Reddit r/dotnet | dropped by user — Reddit API needs app approval; implementation reverted, not in history | – |

### Per-site overrides

| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| R36 | Per-site reader overrides; Hacker News: split reader, article on top, comments below | done | `desktop/Sites.cs` `SiteOverride(Name, Matches, IgnoreFeedBody, NoArticle, Comments)` list; HN matched by `news.ycombinator.com/item?id=` in the feed body, comments from `https://hn.algolia.com/api/v1/items/<id>` as indented text, Ask/Show HN (link = HN) skip the article fetch. Reader `BodyView` rows `*,Auto,*` with `GridSplitter.rows`. No WebView in Avalonia 12, so "원문" = extracted text |

## 3. RSS feed display — entry list, grid, thumbnails

| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| R26 | View bar All/Articles/Pictures/Videos above the feed tree | done | `MainWindow` `_view` (settings `View`), `UpdateViewBar`, `Scope(node)`; view = top folder (`FeedNode.ViewOf`): `Pictures`/`Videos` → grid, rest = Articles; server `exclude=` param (repeatable, folder+subfolders) on `GET /entries` and `POST /entries/read-all` so Articles' "전체" = all minus Pictures/Videos; context menu Pictures/Videos/빼기 via `FeedNode.WithoutView` |
| R16 | Top-level class; `Pictures` feeds as image grid (Folo-like) | done | `FeedNode.IsPictures`, `ListBox.entries.grid` style (WrapPanel cards), `Thumbs` loader, entry `image` |
| R23 | Thumbnails in list + large image in reader | done | list template right-side 72x54 `Thumb`, reader `EntryImage` (`Thumbs.Get(image, 1400)`), `Thumbs` cache keyed by width+url |
| R22 | Feed favicons like Feeder | done | `FeedNode.IconUrl` (`<site host>/favicon.ico`), `Thumbs.Get(url, 32)`; shown in tree, entry meta, cards |
| R53 | YouTube entries: black-and-white thumbnails in the feed list and grid | done | `Sites.IsYouTube` (link host youtube.com/youtu.be or image host *.ytimg.com) → `Thumbs.Get(url, gray: true)` decodes to `WriteableBitmap` and `Grayscale` (Rec. 601 luma, BGRA/RGBA only); cache key includes gray. Reader `EntryImage` stays in color |

## 4. RSS frontend — desktop UI and input

#### Core
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| R30 | Desktop shortcuts like the nvim plugin (`s` star, open link, …) | done | `MainWindow.OnShortcut` (window tunnel KeyDown; skipped in `TextBox` or with Ctrl/Alt): keys from `rss_sample` `keymaps.entries` — `s` star, `m` toggle read, `gx` open link, `]p` more; plus `r` refresh, `j`/`k` move, `yy` copy link (was `y`, see R38), `?` help in status; act on `SelectedEntries`. README desktop section |
| R54 | Hop like the mytools extension: `f` labels each visible body sentence, typing a label selects it (and copies) | done | `desktop/Hop.cs` (`Sentences` regex: ends at `.!?。…`+whitespace or line break; `Labels` fixed-length from 23 keys; `Debug.Assert` self-check in static ctor). `MainWindow`: `HopLayer` Canvas over `BodyScroll` (same grid cell, no hit test); `StartHop` uses `EntryBody.TextLayout.HitTestTextPosition` → `TranslatePoint(..., BodyScroll)`, keeps sentences whose start is in view; `OnShortcut` routes every key to `HopKey` while `_hop != null` (`Key.A–Z` = physical key, IME-proof; Backspace; anything else cancels); hit → `EntryBody.Focus()` + `SelectionStart/End` + `CopyText(..., "문장")`. `BodyScroll.ScrollChanged` → `EndHop`. Body only (not title/comments) |
| R38 | No summary button — keyboard only: summary, translation, copy body / summary / translation | done | panel (`SummaryView`, right of the article) opened by `S` (summary; `s` stays star) / `t` (translation, `native-host/prompts/translate.md`), closed by `Esc`; side tab and 만들기 button removed. `Summarizer.Run(kind, …)`, caches `<id>.md` / `<id>.ko.md`. Copy keys: `yy` link (was `y`), `yb` body (`_readerText`), `ys` summary, `yt` translation (saved results only) |
| R37 | A way to see starred entries (Folo-like "Starred" row) | done | `FeedNode.IsStarred` row under 전체 (key `starred`, star icon); lists `GET /entries?starred=1` within the current view's scope, ignoring 안 읽은 글만; 모두 읽음 is a no-op there (scope = whole view) |
| R52 | Finance: pick daily/weekly bars and range (1w, 1m, 1y, 3y, 10y) | done | `MarketBar` / `MarketRange` combo boxes on `MarketsPage` → `OnMarketOptionChanged` reloads; `Markets.Load(range, bar)` queries Yahoo with `period1`/`period2` (no 3y `range=` exists). `EffectiveBar`: 1w → always 1d, 3y → at least 1wk, 10y → 1mo (~120 points). `Describe` puts the drawn bar in `MarketsNote`; change is vs the previous bar. Selection not persisted |
| R48 | Oil/FX as a chart dashboard instead of feeds (no KOSPI); named Finance, a top view next to Videos | done | view `finance` (5th view button `ViewFinance`; top folder `FeedNode.Finance`, `ViewOf` → "finance", excluded from Articles via `MediaTops`); its "전체" row makes `LoadEntries` show `MarketsPage` (over list+reader columns) and fills `MarketCards` from `desktop/Markets.cs`: Yahoo `v8/finance/chart/<code>?range=1mo&interval=1d` (unofficial, no key) for `CL=F`, `BZ=F`, `KRW=X`, `JPYKRW=X`×100, `^IXIC`; card = last close, change vs previous close (up red / down blue), `Polyline` 280×90, 1-month range; a failing symbol shows its error. Desktop only, nothing stored or synced. 모두 읽음 is a no-op while the dashboard shows; Finance-folder feeds and Starred list entries as usual. No auto refresh (`r`) |
| R17 | Feed link management page | done | `ManagePage` in `MainWindow.axaml` (search, copy links, refresh, set group, delete with confirm flyout), `FeedRow`, `ApiClient.DeleteFeed` |
| R42 | Desktop: ready-made extra profile and a profile switch button in settings | done | `Settings.Profiles` (`Profile(Name, ServerUrl, Token)`) + `ActiveProfile`; first run seeds "기본" (current connection) and "work" (`http://127.0.0.1:8081`, same token); settings flyout `ServerProfileBox` + 프로필 변경 (`OnSwitchProfile` → connect) + name box + 추가 (`OnAddProfile`, from the URL/token fields); `OnConnect` saves URL/token into the active profile; header shows `<profile> · <host>`. Server side per profile: `RSS_PROFILE`, own port |
| R31 | Sort, by date only | done | server `GET /entries?order=asc` (default `desc`; `before` cursor continues in the chosen direction, `api.ai.md`), `EntryFilter.Oldest`; desktop `SortButton` toggles ↑ 오래된순 (default) / ↓ 최신순 (not persisted); test in `ApiTests` |
| R20 | Open links in a chosen browser profile; Edge and Chrome; user's personal profile | done | `desktop/Browsers.cs` (`--profile-directory`, profiles from `User Data/Local State` `profile.info_cache`), settings `Browser`/`BrowserProfile`, `OpenLink`. User's profile: Edge `Profile 1`, Chrome `Profile 2`. Open review items: no way back to "" profile; missing profile dir silently creates a new one (check `Profiles(kind)` before launch) |

#### List actions
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| R9 | Right-click on list items | done | `EntryList`/`FeedTree` `ContextMenu` |
| R10 | Multi-select + open all links | done | `SelectionMode="Multiple"`, `OnOpenSelected`; picking several doesn't auto-mark read |
| R11 | Rename "원문 열기" → "링크 열기"; add copy link | done | reader `OpenButton`/`CopyButton`, menu `OpenSelectedItem`, `OnCopyLinks`/`OnCopyLink` |
| R46 | Desktop: copy a markdown link | done | reader `MD 링크 복사` button + `ym` key → `OnCopyMarkdownLink`: `[title](url)` with `[`/`]` in the title escaped, via `CopyText` |

#### Look and polish
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| R5 | Style the desktop UI | done | `desktop/MainWindow.axaml` `Window.Styles`, theme tokens in `ThemeDictionaries` |
| R6 | Acrylic + weather-driven theme, Seoul via wttr.in | done | `desktop/Weather.cs` (wttr.in `format=j1`, WWO code → `Scene`), `desktop/WeatherBackdrop.cs`, settings `City`/`Scene` |
| R7 | Light-theme friendly scenes: brighter night/rain/storm, visible sun, distinct snow/fog | done | `SceneLook.Of` (all `Dark=false`), `WeatherBackdrop` sun/moon/clouds/mist/ground |
| R8 | Weather indicator as acrylic gradient | done | `WeatherChip` (accent gradient border+fill), panel brushes are `LinearGradientBrush` |
| R33 | Feed tree unread badge always visible next to the scrollbar (was hidden when the pane narrowed) | done | `FeedTree` `ScrollViewer.HorizontalScrollBarVisibility="Disabled"`, header presenter stretched (`TreeViewItem /template/ ContentPresenter#PART_HeaderPresenter`); titles trim |
| R19 | Wider splitter grab area | done | `GridSplitter` style: 13px transparent hit area, -6 margin, 1px line |
| R44 | Desktop: lower the saturation of the text selection color | done | `SelectableTextBlock` style in `MainWindow.axaml`: `SelectionBrush` = theme resource `Selection` (light `#CCD5E1`, dark `#3A4553`), `SelectionForegroundBrush` = `Ink` |
| R45 | Desktop: a drag that starts on blank space (between paragraphs, past line ends) didn't select text | done | Avalonia hit-tests only painted pixels; the same style sets `Background=Transparent` on `SelectableTextBlock`. Drags starting in the reader margin outside the text block still don't select |
| R51 | Desktop: AI side panel width reset to default on every S / t | done | `ShowAiPanel` re-set the column to 380 each call; now saves the column's `ActualWidth` into `_aiWidth` while the panel is visible and reopens at that width. Session-only (not persisted) |

## 5. Google page — calendar, tasks, mail

| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| G4 | Follow the frontend part of rss requirements | done | `desktop/MainWindow.axaml` copies rss `Window.Resources` theme tokens (R5) and shared styles (`TextBlock.muted/section`, `Arc.spinner`, `Button.ghost`); OS Mica/Acrylic with `PlainLayer` fallback (R6, weather scene off); window-level tunnel `OnShortcut` with the rss rule (skip `TextBox` focus and Ctrl/Alt, R30) |
| G5 | This week's events | done | `GoogleApi.Events(7)`: primary calendar, today 00:00 + 7 days, `SingleEvents`, ordered by start, grouped by local date (`M/d (ddd)` ko-KR); all-day = `종일`. One page (250) — `ponytail:` note |
| G6 | Tasks: list, add, complete | done | `@default` list, `ShowCompleted=false`, sorted by `Position`; due shown as UTC date (`GoogleApi.DueLabel`: Tasks stores date-only at 00:00Z). Add: `NewTask` box Enter; complete: checkbox or `x`. Keys `j/k x a r ?` (`GooglePage.ShortcutHelp`) |
| G7 | Keep the OAuth secret in a gitignored file inside the repo | done | `gcal/desktop/client_secret.json`; root `.gitignore` `client_secret*.json`; token store stays in `%LOCALAPPDATA%/gcal-desktop/token` |
| G8 | Add Gmail, with mark read and delete | done | Scope `gmail.modify` (restricted; fine unverified for the owner). `GoogleApi.Mails(n)`: `INBOX` list + `Get` (`Format=Metadata`, From/Subject) via `Parallel.ForEachAsync` max 10 (Gmail ~50 gets/s/user); `SetRead(ids)` = one `batchModify` of the `UNREAD` label; `Trash(ids)` = per-message move to Trash, 10 at a time (permanent delete would need the full `mail.google.com` scope). Token key `TokenUser = "user-gmail"` — bump when `Scopes` change to force re-consent. UI: middle column `MailList` (`ObservableCollection`, unread = `Grid.mail.unread` SemiBold), row buttons ✉/🗑; keys `h/l` switch active list, `j/k` move, `m` toggle read (row replaced in place), `d` trash, `gx`/double-click opens `mail.google.com/mail/u/0/#inbox/<threadId>` in the default browser. `HandleKey` takes "g"+"x" or "gx". Mails load last in `OnRefresh` so a Gmail failure still shows events/tasks. Superseded UI: G9–G16 |
| G9 | Split Calendar+Tasks and Gmail into two top categories | done | `GooglePage`: `CalendarView` / `MailView` grids, header `ToggleButton.cat` `CatCalendar`/`CatMail`, keys `1`/`2`, public `ShowCategory(bool mail)` (for rss view buttons later). `Active` list = `MailList` or `TaskList` by category (old `h`/`l` removed) |
| G15 | Show read mail too, not only unread (user will delete unneeded mail) | done | Already `INBOX` without an unread filter; `MailCount` 30 → 100 |

| G10 | Mail body: list left, reader right | done | `MailView` columns `2*,8,3*`; reader `Border` `SurfaceBg` with `ReaderSubject`, `ReaderMeta` (full From · time), `ReaderBody` `SelectableTextBlock`. `GoogleApi.Body(id)`: `Format=Full`, flatten parts, `text/plain` else `text/html` → `HtmlToText` (regex: drop style/script/head, br and block ends → newline, strip tags, `HtmlDecode`, collapse nbsp/ZWNJ padding; `ponytail:` → AngleSharp if needed; `Debug.Assert` check). `Decode` honors the part's `charset` (`CodePagesEncodingProvider` registered for euc-kr / ks_c_5601-1987), UTF-8 fallback. Session cache `_bodies`. Reader shows the keyboard cursor item / last clicked item (`ShowMail`) |
| G11 | Copy mail body: button + shortcut | done | reader `본문 복사` button, `yb` (same key as R38); `TopLevel.Clipboard.SetTextAsync` |
| G12 | Acrylic-looking background like docs.docker.com, no column dividers, scroll bars only on hover | done | Host `MainWindow.axaml`: layers `PlainLayer` (only without OS acrylic) → `BackdropBase` (translucent linear) → `GlowCool` (radial left) → `GlowWarm` (radial top-right), light/dark in `ThemeDictionaries`, alpha < 1 so Mica/Acrylic shows through. Same idea as R6 (`WeatherBackdrop` behind translucent panels), static here. Page panels transparent; `GridSplitter` transparent (still draggable); `ScrollViewer /template/ ScrollBar` Opacity 0 → 1 on `ScrollViewer:pointerover` (150 ms) |
| G17 | Tasks panel takes 60% of the Calendar+Tasks view | done | `CalendarView` columns `2*,8,3*` |
| G18 | Brighter backdrop tint | done | Light: base `#D9FCFBFA`→`#D9FAF9F7`, warm `#8CFFE9DA`, cool `#73E8F0FA`; dark: base `#B0242428`→`#B028272B`, warm `#70583A28`, cool `#602A3C5C` |
| G19 | System messages top-right, only when needed (no bottom-left status line) | done | `Status` TextBlock removed (root rows `Auto,*`). `GooglePage.Notify(text, error, seconds)`: `Border.float.toast` `Toast` top-right (Margin `0,52,16,0`), Opacity 0↔1 with a 200 ms transition, not hit-testable; `DispatcherTimer` hides it after 2.5 s, errors 8 s in `Danger` (`Border.toast.error`), sign-in wait 180 s. A new message replaces the current one |
| G20 | Shortcut guide popup: button next to refresh, a key to open/close | done | Header `Button.tool` with `IconKeyboard` (`OnGuide`); keys `?` and `F1` toggle, `Esc` closes (`HandleKey` cases "?"/"F1"/"Esc"; host maps `Key.F1`→"F1", `Key.Escape`→"Esc" since named keys have no KeySymbol). Card `Guide` (`Border.float`, 340 px) lists `GooglePage.Shortcuts` (`ShortcutRow(Keys, Desc, IsHeader)`, sections 공통/메일/할 일; keycap `Border.keycap`). `?` no longer writes help text into a status line. Opening the guide hides the toast (same corner). rss already uses `?` for help (G30); on merge, rss `OnShortcut` should hand `?`/F1/Esc to the page while it is shown. The card is now the `ShortcutGuide` UserControl (`desktop/ShortcutGuide.axaml`, owns `ShortcutRow` and the keycap style; `Rows` setter), shared with rss/desk; `GooglePage.HostShortcuts` prepends a host's keys |
| G21 | Pastel: weak navy from top-left, stronger bright red-ish from bottom-right | done | `MainWindow.axaml` ThemeDictionaries: `GlowCool` Center `0%,0%` R `55%,70%` light `#2E2C3E6E` / dark `#4D1A2440`; `GlowWarm` Center `100%,100%` R `85%,100%` light `#B3FFA494` / dark `#99A0463C`; stop 1 = transparent. Tuning = first GradientStop color (AARRGGBB, AA = strength), Center, RadiusX/Y |
| G22 | Tune the backdrop live in the app (instead of a web playground) | done | Package `Avalonia.Controls.ColorPicker` 12.2.0 (theme via `StyleInclude avares://Avalonia.Controls.ColorPicker/Themes/Fluent/Fluent.xaml` in `App.Initialize`). Host-only `desktop/Backdrop.cs` (partial `MainWindow`): card `BackdropCard` with `ColorPicker` `BaseColor`/`CoolColor`/`WarmColor` (alpha = strength) and `Slider` `CoolRadius`/`WarmRadius` (10–160 %, RadiusY = 1.2×X); every change → `_looks[Light|Dark] = BackdropLook(...)` → `ApplyLook` sets `Resources["BackdropBase"/"GlowCool"/"GlowWarm"]` (window's own entries beat ThemeDictionaries), re-applied on `ActualThemeVariantChanged`. Saved to `%LOCALAPPDATA%/gcal-desktop/backdrop.json` on close of the card / window; 기본값 removes this theme's look so the XAML defaults return. Opened by page header palette button `BackdropButton`, shown only when the host sets `GooglePage.BackdropAction` (rss/desktop leaves it null, it has the weather backdrop). `Esc` closes. Events wired in code (XAML needs exact handler types). `Backdrop.cs` is also linked into rss/desk (`#if DESK` picks namespace `RssDesktop`; `SettingsPath` renamed `BackdropPath` to avoid rss's); `Page.BackdropAction` is now set in `Program.cs`, not in `InitBackdrop` |
| G23 | Gradient direction adjustable; current look becomes the default | done | `BackdropLook` + `CoolX/CoolY/WarmX/WarmY` (% of window, defaults 0/0 and 100/100 so older `backdrop.json` loads as before); card sliders `CoolX`/`CoolY`/`WarmX`/`WarmY` set `Center` = `GradientOrigin`; labels 좌상단/우하단 → 번짐 1/번짐 2. Light XAML defaults = saved look: base `#D9FCF8F4`, cool `#2E1D103B` origin 53 %,0 % R 119 %×143 %, warm `#B3FFE9BE` R 129 %×155 %. Dark defaults unchanged |
| G25 | Clean font with Korean + Latin, not too thin, bold still distinct | done | Window `FontFamily="Pretendard, Malgun Gothic, Segoe UI" FontWeight="Medium"` in `gcal/desktop/MainWindow.axaml` and `rss/desk/MainWindow.axaml`; explicit SemiBold/Bold (titles, unread) stay 600/700, two steps above body. Fonts are not in the repo: Pretendard 1.3.9 static OTFs (orioncactus/pretendard release, SIL OFL) installed per-user to `%LOCALAPPDATA%/Microsoft/Windows/Fonts` + HKCU `...\CurrentVersion\Fonts`; missing → Malgun Gothic. NanumSquare Neo (Naver) tried first: Regular too thin, no 500/600 statics (300/400/700/800/900), so Bold-as-body would leave no visible bold. To ship fonts: `.ttf/.otf` as `AvaloniaResource` + `FontFamily="avares://<asm>/Assets/Fonts#Pretendard"` (Avalonia has no URL web-font / unicode-range loading). Keycaps `D2Coding, Consolas, monospace`. Popups (Flyouts) not checked for inherited font |
| G28 | Refresh next to the view titles | done | Header "↻ 새로고침" and its spinner removed; `IconRefresh` ghost button + spinner beside "이번 주 일정" (`Spinner`) and "받은편지함" (`MailSpinner`). Asked for Desk (D12); same in the sample |
| G29 | Tasks with a future due date go to the bottom | done | `GoogleApi.DueGroup(due, today)`: 0 overdue, 1 today or none, 2 later (`Debug.Assert` in the static ctor); `Tasks()` orders by group, then due date within groups 0 and 2, then `Position`. Overdue flag = group 0 |
| G13 | Tasks: overdue first | done | `GoogleApi.Tasks`: overdue (due < today) first by due date, then `Position`; `TaskRow.Overdue` → `Grid.task.overdue TextBlock.due` = `Danger` |
| G14 | Multi-select (Shift etc.) | done | `ListBox SelectionMode="Multiple"` (Shift/Ctrl+click); keys `J`/`K` extend from `_anchor` to `_cursor` via `Selection.SelectRange` (`_keyMoving` guards `OnSelectionChanged`, which resets anchor/cursor on mouse picks). `m` (any unread → all read, else all unread), `d`, `x`, toolbar buttons act on all selected |
| G31 | Calendar + task text selectable/copyable, read-only | done | `EventRow` Title/Location and `TaskRow` Title → `SelectableTextBlock`. Pressing on the text selects text (it handles the pointer, so the ListBoxItem doesn't select); row selection = click outside the text or `j`/`k` |
| G32 | Events selectable like tasks; pick events and tasks together | done | `EventList` nested `ItemsControl` → flat `ListBox` `SelectionMode="Multiple"`; `DayGroup` removed, `EventRow` gains `Day` (label on the first event of each day, else null, shown above the row inside the item). `Active` in the calendar view = `EventList` or `TaskList` (`_eventsActive`); keys `h`/`l` (`UseList`), a mouse pick (AddedItems > 0, so a refresh doesn't flip it) makes a list active (`OnSelectionChanged`). j/k/J/K touch only the active list, the other keeps its selection; `Esc` (guide closed) clears both. `x` stays tasks-only. Guide (section "일정 · 할 일") + README list `h`/`l`, `gx`, `Esc` |
| G33 | `gx` opens the URL in an event/task title: bare URL or markdown `[text](url)` | done | `GoogleApi.LinkIn(title)`: markdown `\[[^\]]*\]\((https?://[^\s)]+)\)` first, else first `https?://[!-~]+` (printable ASCII, stops at Korean) minus trailing `.,;:!?'"<>` and unbalanced `)`/`]`; `Debug.Assert` self-checks in the static ctor. `gx` in the calendar view (`OpenTitleLinks`) opens the distinct links of all selected events and tasks via `Open(url)` (shared with `OpenMail`) via `OpenLink` (rss/desk: chosen browser/profile) or the OS default; none → toast "링크가 없어요." Title text stays raw (no markdown rendering) |
| G16 | Delete icon too small to read | done | was emoji 🗑 at FontSize 12; now `PathIcon` 16px Material Design paths (`IconTrash`, `IconMail`, `IconCopy`, `IconOpen`, `IconCheck` in `UserControl.Resources`) + text label, `Button.tool`; trash turns `Danger` on hover. Row buttons moved to a toolbar above the list (acts on the selection) |

## 6. Desk screen

| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| D2 | Clean Korean + Latin font, not too thin | done | Window `FontFamily="Pretendard, Malgun Gothic, Segoe UI" FontWeight="Medium"`; details in G25 |
| D3 | Three top categories RSS / Calendar+Tasks / Gmail, Ctrl+Tab and Ctrl+Shift+Tab cycle | done | Header `ToggleButton` `TabRss`/`TabCalendar`/`TabMail` (Tag 0/1/2, `OnTab`); `MainWindow.Google.cs` `ShowTab(n)` swaps `ReadingArea`/`GoogleHost`, calls `GooglePage.ShowCategory`; `GoogleShortcut` runs before rss's modifier/TextBox check so Ctrl+Tab works while typing. `GooglePage.CategoryButtonsVisible = false`; `GooglePage.CategoryChanged` syncs tabs when the page's `1`/`2` switch. Replaced the `Google` toggle / `G` key. Was G26 |
| D5 | Shortcut guide popup (G20) in Desk too | done | RSS tab: header keyboard button `OnRssGuide` and `?` (no pending prefix) / `F1` toggle, `Esc` closes `g:ShortcutGuide x:Name="RssGuide"` (rows `RssShortcuts`, same keys as rss `ShortcutHelp`, plus `TabShortcuts`). rss's `?` → status-line help no longer fires (GoogleShortcut handles it first). Google tabs: page guide with `HostShortcuts = TabShortcuts` |
| D6 | Backdrop tuning (G22) in Desk; RSS tab keeps the weather backdrop, Calendar/Tasks/Mail tabs use acrylic | done | `AcrylicLayers` (`BackdropBase`/`GlowCool`/`GlowWarm`, defaults copied into Desk's ThemeDictionaries) above `WeatherBackdrop`. Entering a Google tab (`UseAcrylic`): `InitBackdrop()` once, hide `Backdrop`, `TransparencyLevelHint` Mica/AcrylicBlur, `PlainLayer` only when unsupported. Back to RSS: hide layers and card, `ApplyBackground()` (rss restores weather or its own acrylic; in `auto` it re-fetches the weather). `BackdropCard` (copied from gcal window, top margin 64) opened by the page's palette button (`BackdropAction`), `Esc` closes. Looks shared with the gcal sample (`%LOCALAPPDATA%/gcal-desktop/backdrop.json`). Theme variant stays whatever the weather scene set. Known: rss's 30-min weather timer may re-show the scene under the wash while a Google tab is open (`ponytail:` note) |
| D7 | Drop the RSS mark next to the Desk title; icon on each tab (RSS / Calendar+Tasks / Gmail) | done | Header accent `Border` with the RSS canvas removed. Tabs hold `StackPanel` = 14px `PathIcon` (Material Design: rss, calendar_month, mail) + text |
| D8 | Settings wording: 링크 열기 → profile wording, 서버 연결 → RSS 서버 연결 | done | Settings flyout headers "RSS 서버 연결", "링크를 열 브라우저 · 프로필"; `SettingsButton` tooltip "설정" (it holds server, weather and browser) |
| D9 | RSS refresh next to the view title (e.g. Articles) under the view icons; drop the header refresh; its own shortcut | done | Sidebar `ViewTitle` wrapped in a `DockPanel` with a right-docked ghost refresh `Button` (`OnRefresh`); header refresh removed. `F5` (no modifiers, also while typing) in `GoogleShortcut`: RSS tab → `OnRefresh`, Google tabs → `GooglePage.HandleKey("r")`; listed in `TabShortcuts`. `r` unchanged |
| D10 | Drop the bottom-left status line; bottom-right popups when needed | done | rss code still writes `Status.Text` (linked sources); Desk keeps `Status` as a hidden `TextBlock` and `OnDeskOpened` (Window `Opened`) watches `TextBlock.TextProperty` → `ShowToast` (skips "" and the busy "…"; text starting with "오류" = error). `Border.toast` `Toast` bottom-right (Margin `0,0,16,16`), 200 ms fade, `DispatcherTimer` 2.5–6 s by length, errors 8 s in `Danger`. GooglePage messages too via new `GooglePage.NotifyHost` (null = its own top-right toast, as in the gcal sample) |
| D11 | Weather badge next to the Desk title; server connection info into the settings popup | done | `WeatherChip` moved into the title `StackPanel`; `ServerLabel` (profile · authority, set by rss `MainWindow.Settings.cs`) moved under the "RSS 서버 연결" heading in the settings flyout |
| D12 | Remove the duplicated icons in the page's top row; refresh next to the view titles; backdrop colors into settings | done | GooglePage: header refresh + spinner removed; ghost `IconRefresh` button + `Spinner` beside "이번 주 일정", same + `MailSpinner` beside "받은편지함" (both reload everything; `Run` drives both spinners); header `Grid` named `Header`, `HeaderVisible` replaces `CategoryButtonsVisible`; new `ToggleGuideFromHost()`. Desk: `HeaderVisible = false`, no `BackdropAction`; header keyboard button `OnGuideButton` opens the RSS or page guide by tab; settings flyout "일정·할 일·메일 배경 색 조정" (`OnSettingsBackdrop`, goes to tab 1 if on RSS, opens `BackdropCard`). gcal sample keeps its header (categories, guide, palette) |
| D13 | Feed buttons (subscribe, manage) into settings | done | Header `+ 구독` flyout and 피드 관리 button removed; settings flyout starts with "피드": `NewFeedBox` + `SubscribeButton` (now the add button itself, `OnAddFeed`; rss calls `SubscribeButton.Flyout?.Hide()`, null = no-op) and 피드 관리 (`OnSettingsManage`: closes flyout, switches to RSS tab, `OnOpenManage`) |
| D14 | Remove the Windows title bar (icon + "Desk" caption row); split Windows/macOS in code | done | Window `ExtendClientAreaToDecorationsHint="{OnPlatform False, Windows=True, macOS=True}"`, `ExtendClientAreaTitleBarHeightHint="56"` (= header height), `chrome:WindowDrawnDecorations.TitleBarDecorations="MinimizeButton, MaximizeButton, CloseButton"` (drop `Title`: Avalonia 12 draws its own title bar on Windows and its "Desk" caption overlapped the header title). Header `Border`: `chrome:WindowDecorationProperties.ElementRole="TitleBar"` (`xmlns:chrome="using:Avalonia.Controls.Chrome"`), `Padding` via `OnPlatform` — Windows `16,0,150,0` (OS caption buttons top-right), macOS `80,0,16,0` (traffic lights). Right `StackPanel` (tabs, guide, settings) `ElementRole="User"` so clicks reach the buttons. Other OSes keep the system title bar |
| D15 | Replace the "Desk" header title with the app icon; clicking it opens a context-menu-like menu with 설정 and 단축키 (F1); drop the top-right settings and guide buttons | done | Header left: ghost `Button x:Name="AppMenuButton"` (`ElementRole="User"` so the click is not a title-bar drag) holding a 26px `Image Source="/Assets/icon.png"` (`RenderOptions.BitmapInterpolationMode="None"` to keep pixels crisp), `Button.Flyout` = `MenuFlyout` with two `MenuItem`s: "설정" → `OnMenuSettings`: `Dispatcher.UIThread.Post` then `SettingsButton.Flyout.ShowAt(AppMenuButton)` (posted so the closing menu does not light-dismiss it); "단축키" (`InputGesture` F1) → `OnGuideButton`. Top-right guide button removed. `SettingsButton` stays as a hidden (`IsVisible="False"`) owner of the settings `Flyout` because linked rss `MainWindow.Settings.cs` calls `SettingsButton.Flyout?.Hide()`; Desk's `OnSettingsManage`/`OnSettingsBackdrop` keep working unchanged. Flyout placement `BottomEdgeAlignedLeft`. `WeatherChip` stays right of the icon. Principles rows updated |
| D16 | App icon: pixel-art retro, calligraphic letter D | done | `rss/desk/Assets/icon.png` 256×256 = 64×64 grid × 4px (4× the first 16×16 draft). Orange tile (`Accent` `#E8590C`, no dark outline — 2px transparent margin, 2px highlight, 3px shadow, rounded r 9) + cream `#FFF1D6` calligraphic D (offset-ellipse bowl thick on the right, teardrop top-left, tapered stem, hairline tail), no glyph drop shadow. Generated by a stdlib Python script (supersample 4×4, threshold → no anti-aliasing). Used by `Window.Icon` (Windows taskbar / Alt+Tab), the D15 header button, and `MacAppIcon.Apply()` (`rss/desk/MacAppIcon.cs`, called from `OnDeskOpened`): `NSApplication.setApplicationIconImage:` via libobjc P/Invoke so the Dock / Cmd+Tab icon changes even under `dotnet run`; guarded by `OperatingSystem.IsMacOS()`, DllImport binds lazily so Windows never loads libobjc. Not done: Windows exe file icon (`ApplicationIcon` .ico), macOS `.app` bundle (.icns) |

## 7. Working rules

| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| R13 | Claude must not be able to push | done | `~/.claude/settings.json` deny `Bash(git push:*)`, `Bash(git * push:*)` |
| R21 | Use herdr split panes running Claude as sub-agents (Sonnet for light work) | in use | panes `w7:p3` `helper`, `w7:p4` `helper2`; `herdr agent prompt <name> ... --wait`, `herdr agent read <name> --source recent-unwrapped`; never let two agents edit the same file |

## Contracts (RSS)

- Category = folder path `"a/b"`; `""` = none. Normalized by `Api.Category` (trim segments, drop empties). OPML nesting ⇄ path (`Opml.Parse`/`Write`); `/` inside a folder name becomes `-`.
- `GET /entries?category=` and `POST /entries/read-all?category=` match the folder and all subfolders (`substr` prefix, not `LIKE`).
- `PATCH /feeds/{id} {category}`, `POST /categories/rename {from,to}` (`to=""` lifts contents one level).
- `Entry.image`: migration `0002_entry_image.sql`; picked by `Fetcher.Image`: `media:thumbnail` / image `media:content` (incl. inside `media:group`) → image `enclosure` → first absolute `<img src>`; http(s) only. Migration clears `etag`/`last_modified` once so existing entries get images on next fetch.
- Picture grid trigger: node category is `Pictures` or starts with `Pictures/` (`FeedNode.Pictures`). Grid hides the reader column; double-click opens the link; single click marks read.
- Sync (rev. 2): `RSS_SYNC_DIR` holds `state/<machine>.json` (`{feeds:[{url,title,siteUrl,category,updated,readUntil}], deleted:{url:ts}, marks:[{feedUrl,guid,read,readAt,starred,starredAt}]}`, ts = Unix ms). No OPML file (removed in R29). Merge per item: feed added unless a newer tombstone; folder if remote `updated` newer; delete if local `updated_at` older; flags if remote `*At` newer. Export: all feeds, tombstones within delete TTL, marks with `read_at`/`starred_at` within read TTL or `starred=1`. Server never runs git.

## Known limits / not done

### RSS
- RSS 1.0 (RDF) unsupported → 5 Feeder feeds error (science.org ×3 incl. scirobot, nature.com nmat). Declined for now.
- Other import errors: organism.earth (parser error), substack homepage (not a feed; use `/feed`), blogs.oracle.com 403, reddit r/Trickcal 404.
- Thumbnail cache is unbounded per session (`ponytail:` note in `Thumbs`).
- Masonry (variable-height) layout not done; fixed 240×160 cards.

### Google page
- Only the primary calendar, the default task list, and the latest 100 inbox messages; no pickers, no paging (refresh after deleting brings in older mail).
- HTML mail is shown as extracted text (no images, links not clickable).
- Read-only calendar; no event editing.
- Errors (missing `client_secret.json`, network, revoked token) go to the toast; `r` retries sign-in.

## Constraints from the user

- Replies in 해요체; commit messages English imperative, on `main`, only when asked.
- No pushes by Claude; the sync server is started by the user.
- Repo is public — sync publishes reading state.

## Verify

- `dotnet test server/tests` (64 tests incl. `SyncTests`, `CategoryTests`)
- `dotnet build desktop`
- `dotnet build gcal/desktop`
- Manual: first run opens the browser consent; events and tasks load; add/complete reflect in Google Tasks.
- `dotnet build rss/desk` and `dotnet build gcal/desktop`
- Manual: Ctrl+Tab cycles RSS → 일정·할 일 → 메일; backdrop switches weather ↔ acrylic; `?` opens the right guide per tab; palette card applies live on Google tabs.
