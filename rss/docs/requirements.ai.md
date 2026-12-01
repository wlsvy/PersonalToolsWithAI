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
| 18 | Poll non-RSS sites like feeds; sample Reddit r/dotnet | dropped by user — Reddit API needs app approval; implementation reverted, not in history | – |
| 17 | Feed link management page | done | `ManagePage` in `MainWindow.axaml` (search, copy links, refresh, set group, delete with confirm flyout), `FeedRow`, `ApiClient.DeleteFeed` |
| 16 | Top-level class; `Pictures` feeds as image grid (Folo-like) | done | `FeedNode.IsPictures`, `ListBox.entries.grid` style (WrapPanel cards), `Thumbs` loader, entry `image` |

## Contracts introduced this session
- Category = folder path `"a/b"`; `""` = none. Normalized by `Api.Category` (trim segments, drop empties). OPML nesting ⇄ path (`Opml.Parse`/`Write`); `/` inside a folder name becomes `-`.
- `GET /entries?category=` and `POST /entries/read-all?category=` match the folder and all subfolders (`substr` prefix, not `LIKE`).
- `PATCH /feeds/{id} {category}`, `POST /categories/rename {from,to}` (`to=""` lifts contents one level).
- `Entry.image`: migration `0002_entry_image.sql`; picked by `Fetcher.Image`: `media:thumbnail` / image `media:content` (incl. inside `media:group`) → image `enclosure` → first absolute `<img src>`; http(s) only. Migration clears `etag`/`last_modified` once so existing entries get images on next fetch.
- Picture grid trigger: node category is `Pictures` or starts with `Pictures/` (`FeedNode.Pictures`). Grid hides the reader column; double-click opens the link; single click marks read.
- Sync files in `RSS_SYNC_DIR`: `feeds.opml` + `state.json` (`{feedUrl: {read: [guid], starred: [guid]}}`, sorted, LF). Cycle: fetch → refuse if foreign changes/commits → `reset --hard @{u}` → import (add feeds, OR marks) → write union → commit `Sync RSS state` → push. Git runs with `-c core.autocrlf=false` except the dedicated-clone check.

## Known limits / not done
- RSS 1.0 (RDF) unsupported → 5 Feeder feeds error (science.org ×3 incl. scirobot, nature.com nmat). Declined for now.
- Other import errors: organism.earth (parser error), substack homepage (not a feed; use `/feed`), blogs.oracle.com 403, reddit r/Trickcal 404.
- Sync is union-only: deletes, unread, unstar and category changes stay local. A deleted feed is re-added on the next sync from `feeds.opml` (needs tombstones, e.g. `state.json` `removed: {url: deletedAt}` + local deleted log).
- Thumbnail cache is unbounded per session (`ponytail:` note in `Thumbs`).
- Masonry (variable-height) layout not done; fixed 240×160 cards.

## Constraints from the user
- Replies in 해요체; commit messages English imperative, on `main`, only when asked.
- No pushes by Claude; the sync server is started by the user.
- Repo is public — sync publishes reading state.

## Verify
- `dotnet test server/tests` (57 tests incl. `SyncTests`, `CategoryTests`)
- `dotnet build desktop`
