# Startup: dashboard · buffer restore · cd shortcut (AI)

요약: [startup.md](startup.md)

User request 2026-12-14. Status: implemented 2026-12-14 (core tests pass, desktop builds 0 warnings, app starts on macOS; UI not yet checked by eye, Windows not run). Implementation notes: icons are a `PixelIcon` control (8px `FillRectangle` cells) in `WeatherPalette.cs` instead of a `WriteableBitmap`; `_vim.Pending` already includes `<leader>…`, so no core change; dust LCG runs in doubles to match LuaJIT rounding; settings on macOS live in `~/Library/Application Support/editor/settings.json` (.NET `ApplicationData`). Decisions confirmed by user: full weather port, places in settings.json, dashboard always first (buffers restored behind it), root directory = existing "작업 디렉터리 설정" + shortcut.

Source to port: `~/.config/nvim/lua/config/weather.lua` (read it; port logic and constants 1:1 unless noted).

## Files
| file | change |
|---|---|
| `core/WeatherArt.cs` (new) | pure logic, no Avalonia: `WeatherKind` enum, `KindFromWwo(int)`, `KindFromWmo(int)`, `AirGrade(pm10, pm25)`, `TempLevel(t)`, `Icon(kind)`, `DustIcon(...)`, `MoonIcon(illumination, waxing)` → `string?[N,N]` color keys (N = 20), `MoonNames`, `KindNames` |
| `core.tests/WeatherArtTests.cs` (new) | code→kind tables, grade boundaries (30/80/150, 15/35/75 → index 1..4), moon lit side (waxing → right lit), dust placement deterministic + count clamp + no touching particles, every key resolvable by palette |
| `desktop/WeatherService.cs` (new) | `HttpClient` (timeout 5 s), 3 requests in parallel (`Task.WhenAll` with per-task catch → null), parse `JsonElement` → `WeatherReport(Main?, Air[], Others[])` |
| `desktop/WeatherPalette.cs` (new) | `COLORS` / `SHADES` light/dark tables, `Color Resolve(string key, bool dark)` (lerp for `Name0..15`), `WriteableBitmap Render(string?[,] keys, bool dark)` |
| `desktop/ProbeWindow.Dashboard.cs` (new) | show/hide, build view from report, re-render on `ActualThemeVariantChanged`, key handling while shown |
| `desktop/ProbeWindow.axaml` | `Dashboard` (ScrollViewer + StackPanel `DashboardBody`) in `Grid.Column="2"` after `Editor`, opaque background (`PaletteBg`-like `DashboardBg` resource) |
| `desktop/EditorBuffer.cs` (`Settings`) | `List<WeatherPlace>? WeatherPlaces`, `List<SessionBuffer>? OpenBuffers`, `string? CurrentBuffer` |
| `desktop/ProbeWindow.Buffers.cs` | restore in `InitBuffers`, `SaveSession()` on open/close/current change; `ShowBuffer` hides dashboard |
| `desktop/ProbeWindow.Palette.cs` | `HostLeaderSequences` += `"cd"` → `SetWorkingDirectory`; palette title "작업 디렉터리 설정 (Space cd)"; new command "대시보드" hint "Dashboard home start" |
| `desktop/ProbeWindow.Help.cs` | rows for `Space cd`, dashboard Esc/Enter |
| docs | `workspace.md/.ai.md` (remove "session restore" from Not doing, add sections), `plan.md/.ai.md` link to startup docs |

Keep namespace/patterns of neighbours; partial class `ProbeWindow` per concern like the other `ProbeWindow.*.cs`.

## Weather data
| request | URL | used for |
|---|---|---|
| main | `https://wttr.in/{lat},{lon}?format=j2` (main = places[0]) | `current_condition[0]`: `weatherCode`, `temp_C`, `FeelsLikeC`, `humidity`, `windspeedKmph`; `weather[0].astronomy[0]`: `moon_phase`, `moon_illumination` |
| others | `https://api.open-meteo.com/v1/forecast?latitude=a,b&longitude=x,y&current=temperature_2m,weather_code` (places[1..]) | per place `current.temperature_2m`, `current.weather_code` |
| air | `https://air-quality-api.open-meteo.com/v1/air-quality?latitude=…&longitude=…&current=pm10,pm2_5` (all places, index 0 = main) | `current.pm10`, `current.pm2_5` |

- Open-Meteo returns an object for one place, an array for several → normalise to array.
- Numbers formatted with `CultureInfo.InvariantCulture` in URLs (Windows locale may use `,`).
- wttr.in values are strings → parse invariant.
- Any request failing (timeout, HTTP, JSON, missing property) → that part null; main null → single line "날씨 정보 없음"; air null → grey dust icon + "미세먼지 정보 없음"; others null for a row → "날씨 정보 없음".
- Places = 1 → skip others request and table.
- Do not reuse `rss/desktop/Weather.cs` (different project, different API shape); only the WWO mapping idea is shared.

## Art (core, port of weather.lua)
- Pixel function `(x, y) ∈ [-1,1]` sampled at `((i+0.5)/N)*2-1`. Keys: solid (`AirGood`, `WeatherFog`, …) or shaded `Name{0..15}` via `shade(name, t)` = `name + round(clamp01(t)*15)`.
- Port: `sun`, `cloud_shape`, `cloud`, `cloud_gap`, icons `sunny partly cloudy rain snow thunder fog`, `DUST_CELLS` (LCG seed 7, `seed = (seed*1103515245+12345) % 2^31`, Fisher–Yates from end, `r = seed % k` 0-based), `dust_icon` (2×2 for pm10, 1px for pm2.5, 1-cell margin), `MOON_MAP` + terminator, floor 3 on moon brightness.
- Lua is 1-based; port indices carefully (`MOON_MAP[j+1]:sub(i+1,i+1)` → `MoonMap[j][i]`; DUST shuffle `r = seed % k + 1` in 1-based → 0-based `seed % (k)` with k = count..1). Test: same cell order count as circle cells, deterministic.
- Dust counts: pm10 `clamp(round(pm10/10),1,15)`, pm2.5 `clamp(round(pm25/1.8),2,42)`. Worst grade label = the higher index of the two (tie → pm10).
- Unknown WWO code → rain. WMO: 0 sunny, ≤2 partly, 3 cloudy, 45/48 fog, ≥95 thunder, 71–77/85/86 snow, else rain.
- Waxing = `moon_phase` contains "Waxing" or == "First Quarter".

## Rendering (desktop)
- One `WriteableBitmap` 20×20 per icon (Bgra8888, unpremul alpha 0 for null), shown in `Image` 160×160 with `RenderOptions.BitmapInterpolationMode = None` (crisp pixels). nvim's half-block trick is not needed.
- Layout (centered, top to bottom): row of 3 columns (icon + label, gap ≈ 48px) · main place name (Muted) · "체감 N°C · 습도 N% · 바람 Nkm/h" · "미세먼지 N 등급 · 초미세먼지 N 등급" · table (Grid, columns: name | kind+temp | 미세 N 등급 | 초미세 N 등급). Text font: window UI font; table monospace not required (Grid aligns).
- Colored runs: `TextBlock.Inlines` with `Run` Foreground from palette (same as palette fuzzy highlight code).
- Theme: `dark = ActualThemeVariant == ThemeVariant.Dark`; on `ActualThemeVariantChanged` rebuild from the last report (no refetch).
- Loading state: "날씨 불러오는 중…" (Muted). Ignore a result if a newer fetch started (generation counter).

## Dashboard behaviour
- `InitDashboard()` after `InitBuffers()`; shown on startup; `Opened` focuses editor as before (keys arrive via `OnKeyDown` / `OnGlobalKey`).
- While `Dashboard.IsVisible` in `OnKeyDown` (before vim):
  - `Esc`, `Enter` → hide, handled.
  - Space or `_vim.Pending != ""` (leader in progress) → pass to vim (so `Space ff/fb/cd` work).
  - otherwise handled (swallowed), nothing changes.
  - Global keys (`OnGlobalKey`: palette, F1, Ctrl+S, Ctrl+Tab) unchanged. Ctrl+Tab with one buffer: `SwitchTo` no-op → hide dashboard explicitly in `CycleBuffer`.
- Hide: `ShowBuffer` (open / switch / close / new), `CycleBuffer`. Check `_vim.Pending` property exists; if leader state isn't exposed, expose read-only `bool LeaderPending` in core (+ test).
- Palette "대시보드" → show + refetch.
- Hidden → `Editor.Focus()`.

## Settings
```csharp
public sealed record WeatherPlace(string Name, double Lat, double Lon);
public sealed record SessionBuffer(string Path, int Caret);
// Settings
public List<WeatherPlace>? WeatherPlaces { get; set; }   // null → defaults below, written back on next Save
public List<SessionBuffer>? OpenBuffers { get; set; }    // open order
public string? CurrentBuffer { get; set; }               // path
```
Defaults: 서울 37.5665,126.9780 · 서울 광진 37.5385,127.0823 · 서울 강남 37.5172,127.0473 · 제주 제주시 33.4996,126.5312. Empty list → treat as defaults? No: empty → no weather section ("지점이 없어요"). Only null → defaults.

`JsonSerializer` default options write Korean as `\uXXXX`; set `Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping` + `WriteIndented = true` so the user can edit places by hand.

## Session restore
> Superseded 2026-12-15 by [sessions.ai.md](sessions.ai.md): `Settings.OpenBuffers` / `CurrentBuffer` are gone; start-up loads the `last` session file. The rules below (skip + toast, caret clamp, save points) carry over to `LoadSession` / `SaveSession`.

- `InitBuffers`: for each `OpenBuffers` entry in order → `NewBuffer(id => EditorBuffer.Load(id, path))` (catch IO/Unauthorized/DecoderFallback → count skipped, log line); set `Caret` (clamped later by `ShowBuffer`). Current = entry matching `CurrentBuffer` (PathComparison) else first. None loaded → empty `[No Name]` as today. Skipped > 0 → toast "복원하지 못한 파일 N개".
- `SaveSession()`: `_current.Caret = Editor.CaretOffset` (if not on dashboard-before-first-show… caret field is fine either way), write `OpenBuffers` (only `Path != null`, open order) + `CurrentBuffer` → `TrySave(_settings.Save, "설정 저장")`. Call from: end of `ShowBuffer`, `Remove`, after `SaveCurrent` gives a `[No Name]` a path, and `Closed` (with `InitLayout`'s save — merge into one save).
- Skip saving during restore (flag) so a half-restored list doesn't overwrite the stored one if a load throws something unexpected.

## Cross-OS
- Settings path already `Environment.GetFolderPath(ApplicationData)`; paths stored as OS-native full paths, per machine.
- No P/Invoke, no OS-specific code expected. Bitmap interpolation / `WriteableBitmap` are cross-platform in Avalonia.

## Verify
- `dotnet test editor/core.tests`
- `dotnet build editor/desktop` (0 warnings, as before)
- Run on macOS: dashboard shows, theme switch recolors, Esc/Enter close, `Space ff` from dashboard, restart restores buffers + caret + current, deleted file skipped with toast, `Space cd`.
- Windows not verifiable in this session → state it.

## Not doing
Other dashboard sections (day banner, clock, recent files, projects, buttons), periodic refresh, caching weather between runs, restoring `[No Name]`/unsaved text/undo/buffer ids, IP geolocation.
