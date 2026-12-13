# Feed kind (custom HTML-list feeds) — implementation

요약: [feed-kind.md](feed-kind.md)

Decided (2026-12-14): field `kind: "rss" | "html"`, badge text `HTML`, desktop management page only.

## API contract change
- `Feed` gains `kind`: `"rss"` (default) or `"html"` (URL matched by a `HtmlList.Sites` rule).
- Computed on read, not stored. No DB migration. Additive field: old clients ignore it.
- Applies to every endpoint returning `Feed`: `GET /feeds`, `POST /feeds`, `PATCH /feeds/{id}`, `POST /feeds/{id}/refresh`.
- Update `rss/docs/api.ai.md` line 16:
  `Feed = { id, url, title, siteUrl, category, lastFetched, error, unread, kind }  // kind = "rss" | "html" (server turns an HTML list page into the feed; see HtmlList.cs)`

## Server (`rss/server/src`)
| File | Change |
|------|--------|
| `Store.cs:11` `record Feed` | Add computed property: `public string Kind => HtmlList.Handles(Url) ? "html" : "rss";` Serialized as `kind` by the existing web JSON options. Keep it a body property (not a ctor param) so `SqliteStore` row mapping is untouched. |
| `HtmlList.cs` | No change. `Handles(url)` is the single source of truth (same call `Fetcher.cs:77` uses). |

- Check the Api JSON setup serializes get-only properties (System.Text.Json does by default; confirm no source-gen context limits members — grep `JsonSerializerContext` in `rss/server/src`).
- `SyncSnapshot` (Sync.cs) is a separate type; state files are unaffected. Verify with `git diff rss/state` after a sync run.

### Tests (`rss/server/tests`)
- Add a test that a `Feed` with an MTN reporter URL has `Kind == "html"` and an ordinary feed URL has `"rss"`.
- If an API-level test exists for `GET /feeds` JSON shape, assert `kind` is present.
- Run: `dotnet test rss/server/tests`

## Web (`rss/web`, Vue)
| File | Change |
|------|--------|
| `src/api/client.ts:6` `interface Feed` | Add `kind: "rss" \| "html"` |
| `src/views/Feeds.vue:41-44` `.meta` span | Add `<span v-if="f.kind === 'html'" class="kind" title="서버가 HTML 페이지를 읽어 만든 피드">HTML</span>` next to category. |
| Feeds.vue styles | `.kind`: small muted outline badge; reuse existing color tokens, no new colors. |
- Verify: `npm run build` (and existing tests if any) in `rss/web`.

## Desktop (`rss/desktop`, Avalonia)
| File | Change |
|------|--------|
| `Api.cs:13` `record Feed` | Add `string Kind = "rss"` as last positional param with default so older servers (no `kind`) still deserialize. |
| `Api.cs:128` `record FeedRow` | Add `public bool IsHtml => Feed.Kind == "html";` |
| `MainWindow.axaml:~715` feed row grid | Add a small `Border`/`TextBlock` "HTML" bound `IsVisible="{Binding IsHtml}"`, ToolTip "서버가 HTML 페이지를 읽어 만든 피드". Add a column or place inline after the title; keep existing column widths. |
- Tree (`FeedNode`) unchanged.
- `rss/desk` links `../desktop/*.cs` (Desk.csproj) but has its own `MainWindow.axaml`: apply the same badge to its FeedRow template (`rss/desk/MainWindow.axaml`, `x:DataType="local:FeedRow"`). Verify: `dotnet build rss/desk/Desk.csproj`.
- Cross-OS: pure XAML/C#, no OS-specific code. Verify on macOS; Windows not checkable here — state that in the report.
- Verify: `dotnet build rss/desktop`

## Not doing
- No `kind` column in SQLite, no filter/folder by kind, no nvim-sample UI change.
- No client-side URL pattern copies of `HtmlList.Sites`.
