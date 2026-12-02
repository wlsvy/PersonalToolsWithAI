# Requirements log (AI) — session 2026-12-01

요약: [requirements.md](requirements.md)

User requests from one session, with where each landed. Append new rows; keep the human doc in sync.

## Status

| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 1 | deskcat page `https://deskcat.io/MM-기술/DB마이그레이션/` as RSS | open — waiting on host choice (company PC vs Mac) | planned: server route that calls deskcat MCP `list_tasks` (OAuth `/auth/register`,`/auth/authorize`,`/auth/token`, MCP `https://deskcat.io/mcp`) and renders RSS XML |
| 2 | Go server → C# (.NET) everywhere | done | `server/src/*`, tests `server/tests/*`, docs `server.ai.md` |
| 3 | Simple Avalonia client | done | `desktop/` (Avalonia 12.2, FluentTheme, compiled bindings) |
| 4 | Add HN RSS + commit | done | `feeds.opml` |
| 5 | Style the desktop UI | done | `desktop/MainWindow.axaml` `Window.Styles`, theme tokens in `ThemeDictionaries` |
| 6 | Acrylic + weather-driven theme, Seoul via wttr.in | done | `desktop/Weather.cs` (wttr.in `format=j1`, WWO code → `Scene`), `desktop/WeatherBackdrop.cs`, settings `City`/`Scene` |
| 7 | Light-theme friendly scenes: brighter night/rain/storm, visible sun, distinct snow/fog | done | `SceneLook.Of` (all `Dark=false`), `WeatherBackdrop` sun/moon/clouds/mist/ground |
| 8 | Weather indicator as acrylic gradient | done | `WeatherChip` (accent gradient border+fill), panel brushes are `LinearGradientBrush` |
| 9 | Right-click on list items | done | `EntryList`/`FeedTree` `ContextMenu` |
| 10 | Multi-select + open all links | done | `SelectionMode="Multiple"`, `OnOpenSelected`; picking several doesn't auto-mark read |
| 11 | Rename "원문 열기" → "링크 열기"; add copy link | done | reader `OpenButton`/`CopyButton`, menu `OpenSelectedItem`, `OnCopyLinks`/`OnCopyLink` |
| 12 | Sync between PCs through GitHub (this repo) | done | `server/src/Sync.cs`, env `RSS_SYNC_DIR`/`RSS_SYNC_INTERVAL` (`config.ai.md`), README "PC 간 동기화" |
| 13 | Claude must not be able to push | done | `~/.claude/settings.json` deny `Bash(git push:*)`, `Bash(git * push:*)` |
| 14 | Apply Feeder OPML export | done | imported via `POST /api/v1/opml`, re-exported to `feeds.opml` (71 feeds, 8 folders) |
| 15 | Grouping (categories) | done | nested folder paths, `FeedTree` (`FeedNode.Build`) |
| 17 | Feed link management page | done | `ManagePage` in `MainWindow.axaml` (search, copy links, refresh, set group, delete with confirm flyout), `FeedRow`, `ApiClient.DeleteFeed` |
| 18 | Poll non-RSS sites like feeds; sample Reddit r/dotnet | dropped by user — Reddit API needs app approval; implementation reverted, not in history | – |
| 19 | Wider splitter grab area | done | `GridSplitter` style: 13px transparent hit area, -6 margin, 1px line |
| 20 | Open links in a chosen browser profile; Edge and Chrome; user's personal profile | done | `desktop/Browsers.cs` (`--profile-directory`, profiles from `User Data/Local State` `profile.info_cache`), settings `Browser`/`BrowserProfile`, `OpenLink`. User's profile: Edge `Profile 1`, Chrome `Profile 2`. Open review items: no way back to "" profile; missing profile dir silently creates a new one (check `Profiles(kind)` before launch) |
| 21 | Use herdr split panes running Claude as sub-agents (Sonnet for light work) | in use | panes `w7:p3` `helper`, `w7:p4` `helper2`; `herdr agent prompt <name> ... --wait`, `herdr agent read <name> --source recent-unwrapped`; never let two agents edit the same file |
| 22 | Feed favicons like Feeder | done | `FeedNode.IconUrl` (`<site host>/favicon.ico`), `Thumbs.Get(url, 32)`; shown in tree, entry meta, cards |
| 23 | Thumbnails in list + large image in reader | done | list template right-side 72x54 `Thumb`, reader `EntryImage` (`Thumbs.Get(image, 1400)`), `Thumbs` cache keyed by width+url |
| 24 | Add Folo Pictures list feeds (APOD, 1x.com, Magnum) | open | apod.nasa.gov/apod.rss → 301 HTML; 1x.com no feed; magnumphotos.com/feed/ works but no images; Folo uses RSSHub routes (`rsshub://nasa/apod`-style, `rsshub://1x/latest/awarded`, `rsshub://magnumphotos/magazine`), rsshub.app public → 403. Needs self-hosted RSSHub (`RSS_ALLOW_PRIVATE_FETCH=1`) or og:image extraction |
| 25 | Show full article fetched from the original page (Folo-like) | open | proposal: server fetches entry url via the SSRF-guarded client, extracts `og:image` + main content, caches on the entry |
| 26 | View bar All/Articles/Pictures/Videos above the feed tree | done | `MainWindow` `_view` (settings `View`), `UpdateViewBar`, `Scope(node)`; view = top folder (`FeedNode.ViewOf`): `Pictures`/`Videos` → grid, rest = Articles; server `exclude=` param (repeatable, folder+subfolders) on `GET /entries` and `POST /entries/read-all` so Articles' "전체" = all minus Pictures/Videos; context menu Pictures/Videos/빼기 via `FeedNode.WithoutView` |
| 27 | Move YouTube feeds to the Videos view | done | 35 feeds → `Videos/<old folder>` via `PATCH /feeds/{id}` |
| 28 | Sync rules: deletes propagate; folder, read, starred = last writer wins; read records TTL 3 days; this public repo, `main`, user pushes manually; no app-settings sync | done | migration `0003_sync_clock.sql` (`feeds.updated_at`, `entries.read_at`/`starred_at` in Unix ms, `feed_tombstones`); `IStore.Export/Merge/PruneTombstones`; `Sync.cs` has no git — writes `state/<machine>.json` (own file only) in `RSS_SYNC_DIR`, merges all other machines' files every `RSS_SYNC_INTERVAL` and on shutdown; env `RSS_SYNC_MACHINE`, `RSS_SYNC_READ_TTL` (72h), `RSS_SYNC_DELETE_TTL` (720h); tests `SyncTests` |
| 29 | Drop `feeds.opml` — state files are enough | done | sync no longer writes OPML; `rss/feeds.opml` deleted; OPML only via `GET/POST /api/v1/opml` (README) |
| 16 | Top-level class; `Pictures` feeds as image grid (Folo-like) | done | `FeedNode.IsPictures`, `ListBox.entries.grid` style (WrapPanel cards), `Thumbs` loader, entry `image` |

## Contracts introduced this session
- Category = folder path `"a/b"`; `""` = none. Normalized by `Api.Category` (trim segments, drop empties). OPML nesting ⇄ path (`Opml.Parse`/`Write`); `/` inside a folder name becomes `-`.
- `GET /entries?category=` and `POST /entries/read-all?category=` match the folder and all subfolders (`substr` prefix, not `LIKE`).
- `PATCH /feeds/{id} {category}`, `POST /categories/rename {from,to}` (`to=""` lifts contents one level).
- `Entry.image`: migration `0002_entry_image.sql`; picked by `Fetcher.Image`: `media:thumbnail` / image `media:content` (incl. inside `media:group`) → image `enclosure` → first absolute `<img src>`; http(s) only. Migration clears `etag`/`last_modified` once so existing entries get images on next fetch.
- Picture grid trigger: node category is `Pictures` or starts with `Pictures/` (`FeedNode.Pictures`). Grid hides the reader column; double-click opens the link; single click marks read.
- Sync (rev. 2): `RSS_SYNC_DIR` holds `state/<machine>.json` (`{feeds:[{url,title,siteUrl,category,updated}], deleted:{url:ts}, marks:[{feedUrl,guid,read,readAt,starred,starredAt}]}`, ts = Unix ms). No OPML file (removed in #29). Merge per item: feed added unless a newer tombstone; folder if remote `updated` newer; delete if local `updated_at` older; flags if remote `*At` newer. Export: all feeds, tombstones within delete TTL, marks with `read_at`/`starred_at` within read TTL or `starred=1`. Server never runs git.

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
- `dotnet test server/tests` (57 tests incl. `SyncTests`, `CategoryTests`)
- `dotnet build desktop`
