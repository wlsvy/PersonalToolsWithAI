# Config (AI)

요약: [config.md](config.md)

Single source of truth for every tunable. Code reads config only through `Config.cs` (server), the settings model (web app), `setup()` opts (nvim). No literal defaults elsewhere. Defaults below are user-confirmed (2026-11-05).

## Server (env, parsed in `Config.cs`)
| Env | Type | Default | Notes |
|---|---|---|---|
| `RSS_ADDR` | host:port | `127.0.0.1:8080` | bind local only; phone reaches it through Tailscale serve |
| `RSS_DB` | path | `./rss.db` | SQLite file |
| `RSS_TOKEN` | string | – (required) | refuse to start if empty |
| `RSS_INTERVAL` | duration | `30m` | fetch loop period |
| `RSS_FETCH_TIMEOUT` | duration | `20s` | per feed request |
| `RSS_FETCH_CONCURRENCY` | int | `4` | parallel feed fetches |
| `RSS_MAX_FEED_BYTES` | int | `10485760` (10MB) | cap on feed body |
| `RSS_MAX_OPML_BYTES` | int | `2097152` (2MB) | POST /opml body limit |
| `RSS_PAGE_DEFAULT` | int | `50` | GET /entries default limit |
| `RSS_PAGE_MAX` | int | `200` | GET /entries max limit |
| `RSS_USER_AGENT` | string | `rss-server/<version>` | fetch UA |
| `RSS_WEB_DIR` | path | empty | built web app (`web/dist`); empty = API only, no static serving |
| `RSS_MAX_JSON_BYTES` | int | `65536` (64KB) | JSON request body limit |
| `RSS_READ_HEADER_TIMEOUT` | duration | `10s` | Kestrel `RequestHeadersTimeout` |
| `RSS_SHUTDOWN_TIMEOUT` | duration | `10s` | graceful shutdown wait |
| `RSS_ALLOW_PRIVATE_FETCH` | bool | `false` | allow feed fetches to loopback/private/link-local/CGNAT (incl. Tailscale 100.64/10) IPs; needed for local RSSHub etc. When false, HTTP(S)_PROXY env is ignored for feed fetches |
| `RSS_SYNC_DIR` | path | empty | folder inside the normal repo checkout (e.g. `.../PersonalToolsWithAI/rss`); empty = sync off. Server never runs git — user commits/pulls/pushes by hand. Writes `state/<machine>.json` (own snapshot; reads all). No OPML is written — export via `GET /api/v1/opml` |
| `RSS_PROFILE` | string | empty | named profile (`[a-z0-9_-]+`): default DB becomes `./rss-<profile>.db` (unless `RSS_DB` is set) and sync files go to `state/<profile>/`; profiles never merge each other's files. Empty = `./rss.db`, `state/` |
| `RSS_SYNC_INTERVAL` | duration | `10m` | merge + write period; also runs once on shutdown |
| `RSS_SYNC_MACHINE` | string | OS machine name | names this machine's state file; lowercased, chars outside `[a-z0-9_-]` → `-` |
| `RSS_SYNC_READ_TTL` | duration | `72h` | read records dropped from the file this long after being read (DB keeps the flag); stars never expire |
| `RSS_SYNC_DELETE_TTL` | duration | `720h` | how long feed-deletion tombstones stay in the file |
- `--sync` (CLI switch): run one sync (`Sync.RunOnce`) with the env above and exit; no web host. Without `RSS_SYNC_DIR` it uses the nearest folder above the app that holds `sync.sh` (this repo's `rss/`). Used by `rss/sync.sh`.
- Validation at startup: bad duration/int, non-positive values, `RSS_PAGE_DEFAULT > RSS_PAGE_MAX` → exit with message. Durations use Go syntax (`30m`, `1h30m`, `500ms`) so existing env files keep working. `RSS_ADDR` `:8080` = all interfaces.
- Optional `.env` loading: no (keep env only; launchd/shell provides it).

## Web app dev (vite.config.ts)
| Env | Default | Notes |
|---|---|---|
| `RSS_DEV_SERVER` | `http://127.0.0.1:8080` | `npm run dev` proxies `/api` here |

## Web app (PWA, settings model)
| Key | Storage | Notes |
|---|---|---|
| `serverUrl` | localStorage | empty = same origin (default, since the server serves the app) |
| `token` | localStorage | XSS mitigated by server sanitize + CSP |

## nvim (`require("rss_sample").setup{}`)
| Opt | Default | Fallback |
|---|---|---|
| `url` | – | env `RSS_URL` |
| `token` | – | env `RSS_TOKEN` |
| `api_base` | `/api/v1` | |
| `page_size` | nil (server default) | |
| `keymaps` | see [nvim.ai.md](nvim.ai.md) | |
| `render` | `"auto"` (pandoc if found) | `"pandoc"` / `"strip"` |

## Deployment profile: this Mac (current)
- Run `rss-server` (`dotnet publish` output) with env from a launchd plist (`~/Library/LaunchAgents/`) or shell; DB under `~/Library/Application Support/rss/` suggested via `RSS_DB`.
- Phone: Tailscale on Mac + phone; `tailscale serve --bg 8080` → `https://<mac>.<tailnet>.ts.net`. Not in code; ops only.
- Cloud later = same binary, different env. Nothing Mac-specific in code.
