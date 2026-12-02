# Requirements log (AI) — since session 2026-12-01

요약: [requirements.md](requirements.md)

User requests from one session, with where each landed. Add a new row with the next number under the matching topic; keep the human doc in sync (same topics).

## Status by topic

Numbers are request order and never change. Within a topic: core first, fine-tuning below.

### 1. Architecture — server, storage, sync, profiles
#### Core
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 2 | Go server → C# (.NET) everywhere | done | `server/src/*`, tests `server/tests/*`, docs `server.ai.md` |
| 3 | Simple Avalonia client | done | `desktop/` (Avalonia 12.2, FluentTheme, compiled bindings) |
| 12 | Sync between PCs through GitHub (this repo) | done | `server/src/Sync.cs`, env `RSS_SYNC_DIR`/`RSS_SYNC_INTERVAL` (`config.ai.md`), README "PC 간 동기화" |
| 28 | Sync rules: deletes propagate; folder, read, starred = last writer wins; read records TTL 3 days; this public repo, `main`, user pushes manually; no app-settings sync | done | migration `0003_sync_clock.sql` (`feeds.updated_at`, `entries.read_at`/`starred_at` in Unix ms, `feed_tombstones`); `IStore.Export/Merge/PruneTombstones`; `Sync.cs` has no git — writes `state/<machine>.json` (own file only) in `RSS_SYNC_DIR`, merges all other machines' files every `RSS_SYNC_INTERVAL` and on shutdown; env `RSS_SYNC_MACHINE`, `RSS_SYNC_READ_TTL` (72h), `RSS_SYNC_DELETE_TTL` (720h); tests `SyncTests` |
| 41 | Separate sync by profile name (token stays auth only; user agreed tokens shouldn't identify profiles) | done | env `RSS_PROFILE` (`Config.Profile`, `[a-z0-9_-]+`): default DB `./rss-<profile>.db`, sync dir `state/<profile>/` (`Sync.RunOnce`); `sync.sh [profile]` sets it, DB `server/src/rss-<profile>.db`, commit message tagged. Test `ProfilesDoNotSeeEachOther`. Desktop switcher: #42 |

#### Detail
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 32 | Sync a per-feed read watermark: newest published time among read entries | done | `SyncFeed.ReadUntil` (Unix s, `readUntil` in `state/<machine>.json`; old files default 0), `Store.Export` = `MAX(published) WHERE read = 1`; `Store.Merge` marks `read = 1` where `read = 0 AND read_at = 0 AND published <= readUntil` (`read_at` stays 0, so not re-exported as a mark; explicit local read/unread wins). Test `ReadWatermarkCoversExpiredRecords` |
| 39 | Starred entries survive sync even when the other machine never saw the entry; deleting a feed may delete its starred entries | done | `SyncMark` gains `url,title,author,published,image` (written only for starred marks, omitted when default); `Store.Merge` INSERTs a missing starred entry under the same feed url (`ON CONFLICT DO NOTHING`, only if subscribed there), then flags merge as before; body via `GET /entries/{id}/article`. Feed delete still cascades (user OK). Old files merge unchanged. Test `StarredEntryReachesMachineThatNeverSawIt` |
| 29 | Drop `feeds.opml` — state files are enough | done | sync no longer writes OPML; `rss/feeds.opml` deleted; OPML only via `GET/POST /api/v1/opml` (README) |
| 40 | Token may live in the repo (vibe-coding tool); small script + `dotnet run` switch for a manual sync | done | `server --sync` (Program.cs: one `Sync.RunOnce`, no web host, needs `RSS_SYNC_DIR`); `rss/sync.sh`: `git pull --rebase --autostash` → `--sync` → `git commit -- state` (push left to the user), token/DB path inline, `pwd -W` for Windows paths |
| 43 | Summary cache must not mix profiles; old cache files expire | done | `Summarizer.Profile` (set in `OnConnect`; default profile = cache root, others `summaries/<profile>/`), path fixed at run start; `Summarizer.Prune(5 days)` on app start (write time, all profiles) |

### 2. Features — feeds and article content
#### Core
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 34 | Article text when the feed has little/no body (e.g. hankyung); plain text is enough; follow folo.nvim; no og:image | done | server `GET /entries/{id}/article` → `{content}` (`Fetcher.Article`: SSRF-guarded client, HTML only, `RSS_MAX_FEED_BYTES` cap, sanitized, cached in `entries.article`, migration `0004_entry_article.sql`; 502 on fetch failure); `Article.Extract` (AngleSharp): drop script/style/noscript/svg/iframe/nav/header/footer/aside/form, then `[itemprop=articleBody]` → largest `<article>` → `<main>` → `<body>`. Desktop appends it when feed text < 200 chars (`ThinChars`). Tests `ArticleTests` |
| 35 | Claude summary per article like mytools (side tab) | done | reader right side tab ✦ 요약 opens a 380px panel beside the article (splitter; stays open across entries; opening summarizes the current entry, switching entries only shows a cached summary or a 만들기 button); `desktop/Summarizer.cs` runs `claude -p --model sonnet --system-prompt <native-host/prompts/summary.md or sites/<host label>.md> --tools "" --no-session-persistence --setting-sources "" --strict-mcp-config` in temp cwd, text on stdin; cached in `%LOCALAPPDATA%/rss-desktop/summaries/<id>.md`; markdown shown as plain text; prompts found by walking up from the app dir |
| 15 | Grouping (categories) | done | nested folder paths, `FeedTree` (`FeedNode.Build`) |
| 16 | Top-level class; `Pictures` feeds as image grid (Folo-like) | done | `FeedNode.IsPictures`, `ListBox.entries.grid` style (WrapPanel cards), `Thumbs` loader, entry `image` |
| 36 | Per-site reader overrides; Hacker News: split reader, article on top, comments below | done | `desktop/Sites.cs` `SiteOverride(Name, Matches, IgnoreFeedBody, NoArticle, Comments)` list; HN matched by `news.ycombinator.com/item?id=` in the feed body, comments from `https://hn.algolia.com/api/v1/items/<id>` as indented text, Ask/Show HN (link = HN) skip the article fetch. Reader `BodyView` rows `*,Auto,*` with `GridSplitter.rows`. No WebView in Avalonia 12, so "원문" = extracted text |

#### Detail
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 14 | Apply Feeder OPML export | done | imported via `POST /api/v1/opml`, re-exported to `feeds.opml` (71 feeds, 8 folders) |
| 4 | Add HN RSS + commit | done | `feeds.opml` |
| 27 | Move YouTube feeds to the Videos view | done | 35 feeds → `Videos/<old folder>` via `PATCH /feeds/{id}` |

#### Dropped / open
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 25 | Show full article fetched from the original page (Folo-like) | superseded by #34 (text only, no og:image) | was proposal: server fetches entry url via the SSRF-guarded client, extracts `og:image` + main content, caches on the entry |
| 24 | Add Folo Pictures list feeds (APOD, 1x.com, Magnum) | open | apod.nasa.gov/apod.rss → 301 HTML; 1x.com no feed; magnumphotos.com/feed/ works but no images; Folo uses RSSHub routes (`rsshub://nasa/apod`-style, `rsshub://1x/latest/awarded`, `rsshub://magnumphotos/magazine`), rsshub.app public → 403. Needs self-hosted RSSHub (`RSS_ALLOW_PRIVATE_FETCH=1`) or og:image extraction |
| 1 | deskcat page `https://deskcat.io/MM-기술/DB마이그레이션/` as RSS | dropped by user (2026-12-02) after research: no RSS/webhook/REST, robots `Disallow: /`; would need a client_credentials bridge to the MCP `list_tasks` (fields unverified) | – |
| 18 | Poll non-RSS sites like feeds; sample Reddit r/dotnet | dropped by user — Reddit API needs app approval; implementation reverted, not in history | – |

### 3. Frontend — desktop UI and input
#### Core
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 26 | View bar All/Articles/Pictures/Videos above the feed tree | done | `MainWindow` `_view` (settings `View`), `UpdateViewBar`, `Scope(node)`; view = top folder (`FeedNode.ViewOf`): `Pictures`/`Videos` → grid, rest = Articles; server `exclude=` param (repeatable, folder+subfolders) on `GET /entries` and `POST /entries/read-all` so Articles' "전체" = all minus Pictures/Videos; context menu Pictures/Videos/빼기 via `FeedNode.WithoutView` |
| 30 | Desktop shortcuts like the nvim plugin (`s` star, open link, …) | done | `MainWindow.OnShortcut` (window tunnel KeyDown; skipped in `TextBox` or with Ctrl/Alt): keys from `rss_sample` `keymaps.entries` — `s` star, `m` toggle read, `gx` open link, `]p` more; plus `r` refresh, `j`/`k` move, `yy` copy link (was `y`, see #38), `?` help in status; act on `SelectedEntries`. README desktop section |
| 38 | No summary button — keyboard only: summary, translation, copy body / summary / translation | done | panel (`SummaryView`, right of the article) opened by `S` (summary; `s` stays star) / `t` (translation, `native-host/prompts/translate.md`), closed by `Esc`; side tab and 만들기 button removed. `Summarizer.Run(kind, …)`, caches `<id>.md` / `<id>.ko.md`. Copy keys: `yy` link (was `y`), `yb` body (`_readerText`), `ys` summary, `yt` translation (saved results only) |
| 37 | A way to see starred entries (Folo-like "Starred" row) | done | `FeedNode.IsStarred` row under 전체 (key `starred`, star icon); lists `GET /entries?starred=1` within the current view's scope, ignoring 안 읽은 글만; 모두 읽음 is a no-op there (scope = whole view) |
| 17 | Feed link management page | done | `ManagePage` in `MainWindow.axaml` (search, copy links, refresh, set group, delete with confirm flyout), `FeedRow`, `ApiClient.DeleteFeed` |
| 42 | Desktop: ready-made extra profile and a profile switch button in settings | done | `Settings.Profiles` (`Profile(Name, ServerUrl, Token)`) + `ActiveProfile`; first run seeds "기본" (current connection) and "work" (`http://127.0.0.1:8081`, same token); settings flyout `ServerProfileBox` + 프로필 변경 (`OnSwitchProfile` → connect) + name box + 추가 (`OnAddProfile`, from the URL/token fields); `OnConnect` saves URL/token into the active profile; header shows `<profile> · <host>`. Server side per profile: `RSS_PROFILE`, own port |
| 31 | Sort, by date only | done | server `GET /entries?order=asc` (default `desc`; `before` cursor continues in the chosen direction, `api.ai.md`), `EntryFilter.Oldest`; desktop `SortButton` toggles ↑ 오래된순 (default) / ↓ 최신순 (not persisted); test in `ApiTests` |
| 20 | Open links in a chosen browser profile; Edge and Chrome; user's personal profile | done | `desktop/Browsers.cs` (`--profile-directory`, profiles from `User Data/Local State` `profile.info_cache`), settings `Browser`/`BrowserProfile`, `OpenLink`. User's profile: Edge `Profile 1`, Chrome `Profile 2`. Open review items: no way back to "" profile; missing profile dir silently creates a new one (check `Profiles(kind)` before launch) |

#### List actions
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 9 | Right-click on list items | done | `EntryList`/`FeedTree` `ContextMenu` |
| 10 | Multi-select + open all links | done | `SelectionMode="Multiple"`, `OnOpenSelected`; picking several doesn't auto-mark read |
| 11 | Rename "원문 열기" → "링크 열기"; add copy link | done | reader `OpenButton`/`CopyButton`, menu `OpenSelectedItem`, `OnCopyLinks`/`OnCopyLink` |
| 46 | Desktop: copy a markdown link | done | reader `MD 링크 복사` button + `ym` key → `OnCopyMarkdownLink`: `[title](url)` with `[`/`]` in the title escaped, via `CopyText` |

#### Look and polish
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 5 | Style the desktop UI | done | `desktop/MainWindow.axaml` `Window.Styles`, theme tokens in `ThemeDictionaries` |
| 6 | Acrylic + weather-driven theme, Seoul via wttr.in | done | `desktop/Weather.cs` (wttr.in `format=j1`, WWO code → `Scene`), `desktop/WeatherBackdrop.cs`, settings `City`/`Scene` |
| 7 | Light-theme friendly scenes: brighter night/rain/storm, visible sun, distinct snow/fog | done | `SceneLook.Of` (all `Dark=false`), `WeatherBackdrop` sun/moon/clouds/mist/ground |
| 8 | Weather indicator as acrylic gradient | done | `WeatherChip` (accent gradient border+fill), panel brushes are `LinearGradientBrush` |
| 22 | Feed favicons like Feeder | done | `FeedNode.IconUrl` (`<site host>/favicon.ico`), `Thumbs.Get(url, 32)`; shown in tree, entry meta, cards |
| 23 | Thumbnails in list + large image in reader | done | list template right-side 72x54 `Thumb`, reader `EntryImage` (`Thumbs.Get(image, 1400)`), `Thumbs` cache keyed by width+url |
| 33 | Feed tree unread badge always visible next to the scrollbar (was hidden when the pane narrowed) | done | `FeedTree` `ScrollViewer.HorizontalScrollBarVisibility="Disabled"`, header presenter stretched (`TreeViewItem /template/ ContentPresenter#PART_HeaderPresenter`); titles trim |
| 19 | Wider splitter grab area | done | `GridSplitter` style: 13px transparent hit area, -6 margin, 1px line |
| 44 | Desktop: lower the saturation of the text selection color | done | `SelectableTextBlock` style in `MainWindow.axaml`: `SelectionBrush` = theme resource `Selection` (light `#CCD5E1`, dark `#3A4553`), `SelectionForegroundBrush` = `Ink` |
| 45 | Desktop: a drag that starts on blank space (between paragraphs, past line ends) didn't select text | done | Avalonia hit-tests only painted pixels; the same style sets `Background=Transparent` on `SelectableTextBlock`. Drags starting in the reader margin outside the text block still don't select |

### 4. Working rules
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 13 | Claude must not be able to push | done | `~/.claude/settings.json` deny `Bash(git push:*)`, `Bash(git * push:*)` |
| 21 | Use herdr split panes running Claude as sub-agents (Sonnet for light work) | in use | panes `w7:p3` `helper`, `w7:p4` `helper2`; `herdr agent prompt <name> ... --wait`, `herdr agent read <name> --source recent-unwrapped`; never let two agents edit the same file |

## Contracts introduced this session
- Category = folder path `"a/b"`; `""` = none. Normalized by `Api.Category` (trim segments, drop empties). OPML nesting ⇄ path (`Opml.Parse`/`Write`); `/` inside a folder name becomes `-`.
- `GET /entries?category=` and `POST /entries/read-all?category=` match the folder and all subfolders (`substr` prefix, not `LIKE`).
- `PATCH /feeds/{id} {category}`, `POST /categories/rename {from,to}` (`to=""` lifts contents one level).
- `Entry.image`: migration `0002_entry_image.sql`; picked by `Fetcher.Image`: `media:thumbnail` / image `media:content` (incl. inside `media:group`) → image `enclosure` → first absolute `<img src>`; http(s) only. Migration clears `etag`/`last_modified` once so existing entries get images on next fetch.
- Picture grid trigger: node category is `Pictures` or starts with `Pictures/` (`FeedNode.Pictures`). Grid hides the reader column; double-click opens the link; single click marks read.
- Sync (rev. 2): `RSS_SYNC_DIR` holds `state/<machine>.json` (`{feeds:[{url,title,siteUrl,category,updated,readUntil}], deleted:{url:ts}, marks:[{feedUrl,guid,read,readAt,starred,starredAt}]}`, ts = Unix ms). No OPML file (removed in #29). Merge per item: feed added unless a newer tombstone; folder if remote `updated` newer; delete if local `updated_at` older; flags if remote `*At` newer. Export: all feeds, tombstones within delete TTL, marks with `read_at`/`starred_at` within read TTL or `starred=1`. Server never runs git.

## Known limits / not done
- RSS 1.0 (RDF) unsupported → 5 Feeder feeds error (science.org ×3 incl. scirobot, nature.com nmat). Declined for now.
- Other import errors: organism.earth (parser error), substack homepage (not a feed; use `/feed`), blogs.oracle.com 403, reddit r/Trickcal 404.
- Thumbnail cache is unbounded per session (`ponytail:` note in `Thumbs`).
- Masonry (variable-height) layout not done; fixed 240×160 cards.

## Constraints from the user
- Replies in 해요체; commit messages English imperative, on `main`, only when asked.
- No pushes by Claude; the sync server is started by the user.
- Repo is public — sync publishes reading state.

## Verify
- `dotnet test server/tests` (62 tests incl. `SyncTests`, `CategoryTests`)
- `dotnet build desktop`
