# Server (AI)

요약: [server.md](server.md)

## Layout
```
server/                    (repo-root global.json opts `dotnet test` into Microsoft.Testing.Platform for xunit v3, from any cwd)
  src/                     ASP.NET Core minimal API, net11.0, assembly `rss-server`
    Program.cs             wiring only: Config.Load → Api.Build → RunAsync (graceful shutdown by the host)
    Config.cs              env → Config; keys/defaults defined in config.ai.md, nowhere else; Go-style durations
    Store.cs               domain records (Feed, Entry, EntryFilter, UnreadCount) + IStore + SqliteStore
    migrations/*.sql       embedded resources, applied by PRAGMA user_version
    FeedClient.cs          HttpClient with SSRF guard, IsPublic, WebUrl
    HtmlList.cs            custom feeds: list pages without RSS → SyndicationFeed (per-site CSS selector rules)
    Fetcher.cs             BackgroundService: conditional GET, SyndicationFeed parse, HtmlSanitizer, store upsert
    Opml.cs                XDocument Parse/Write; no store dependency
    Api.cs                 /api/v1 endpoints, auth middleware, error mapping, JSON body limits
                           + static files for `RSS_WEB_DIR` at `/` with SPA fallback (no auth on static; auth on /api/v1)
  tests/                   xunit v3; real Kestrel on 127.0.0.1:0 for API and test feeds
```
- Dependency direction: Api, Fetcher → IStore. Only Api.Build constructs `SqliteStore`.
- Deps: `Microsoft.Data.Sqlite`, `System.ServiceModel.Syndication`, `HtmlSanitizer`. Nothing else.
- DB file is compatible with the earlier Go server (same schema, same `user_version`).

## Store interface (sketch)
```csharp
interface IStore {
    List<Feed> ListFeeds();
    Feed GetFeed(long id);
    Feed AddFeed(string url, string category);
    void DeleteFeed(long id);
    void UpdateFeedMeta(long id, FeedMeta m);           // title, site_url, etag, last_modified, last_fetched, error
    void UpsertEntries(long feedId, IEnumerable<Entry> es);
    List<Entry> ListEntries(EntryFilter f);              // feed, unread, starred, limit, before cursor
    Entry GetEntry(long id);
    void UpdateEntry(long id, bool? read, bool? starred);
    void MarkAllRead(long? feedId);
    (List<UnreadCount> Feeds, int Total) UnreadCounts();
}
```
- `NotFoundException` / `DuplicateException`; Api maps to 404 / 409. `ApiException(status, msg)` for 400s.
- `AddFeed` uses `INSERT ... ON CONFLICT DO NOTHING RETURNING id`; no row → `DuplicateException`.
- SQL parameters are named `$0, $1, ...` in argument order.

## Schema (SQLite)
- `feeds(id INTEGER PK, url TEXT UNIQUE NOT NULL, title, site_url, category, etag, last_modified, last_fetched INTEGER, error TEXT)`
- `entries(id INTEGER PK, feed_id REFERENCES feeds ON DELETE CASCADE, guid NOT NULL, url, title, author, content, published INTEGER, read INTEGER DEFAULT 0, starred INTEGER DEFAULT 0, UNIQUE(feed_id, guid))`
- Index `entries(published DESC, id DESC)`. Foreign keys on (connection string), WAL.
- Migrations: ordered embedded SQL + `user_version`.

## Fetcher rules
- Formats: RSS 2.0 and Atom 1.0 (SyndicationFeed), RSS 1.0/RDF (`Fetcher.ParseRdf`). JSON Feed is not supported.
- Dates and links parse leniently: an unparseable date counts as missing, a bad link as empty.
- guid fallback: item id → link → `sha256:` hash(title + "\0" + published).
- published fallback: Published → Updated → fetch time.
- content: `content:encoded` → Atom content → summary/description. author: name → `dc:creator` → email.
- Upsert keeps `read`/`starred` (ON CONFLICT updates only title/content/url/author).
- `If-None-Match` / `If-Modified-Since`; 304 → only update last_fetched.
- `HttpClient.Timeout`, body read capped at `MaxFeedBytes`, User-Agent set, DTDs ignored. Errors stored in `feeds.error`, never crash loop.
- SSRF guard (`FeedClient.cs`): unless `AllowPrivateFetch`, `SocketsHttpHandler.ConnectCallback` resolves DNS and connects only to public IPs (deny list: private/loopback/link-local/multicast/CGNAT/reserved; NAT64/6to4 embedded IPv4 checked), which covers redirects + DNS rebinding; `UseProxy = false` so env proxies cannot bypass it. Redirects: http(s) only, max 10.
- Entry `url` / feed `siteUrl` kept only if absolute http(s) (`WebUrl`), so clients never receive `javascript:`/`data:` links.
- Loop: PeriodicTimer(Interval); feeds fetched with bounded concurrency (`Parallel.ForEachAsync`); also on-demand `Refresh(id)`.

## API v1 contract
See [api.ai.md](api.ai.md) (single source of truth).

## Tests
- Store: upsert keeps read state; cascade delete; reopen skips applied migrations.
- Fetcher: local Kestrel RSS/Atom; 304 path; sanitize strips `<script>`; guid fallback; lenient dates; private address blocked; IsPublic table.
- OPML: round trip, nested categories, DTD rejected.
- Api: 401 without token; add feed → paginate → PATCH read → unread count → read-all → OPML export/import; SPA fallback.

## Verify
`cd rss/server && dotnet test tests`; `RSS_TOKEN=dev dotnet run --project src`; curl flow with https://go.dev/blog/feed.atom.
