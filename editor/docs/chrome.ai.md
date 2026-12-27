# Window chrome: icon · title bar · pane frames · weather backdrop (AI)

요약: [chrome.md](chrome.md)

Requests E10, E12, E13, E14 (2026-12-14). Status: implemented 2026-12-15 (`desktop/ProbeWindow.Chrome.cs`, `ProbeWindow.axaml`); app start checked on macOS (no screenshot permission → layout not checked by eye); Windows untested. User decisions: frames as bordered panes with a title in the top edge (reference: terminal-editor screenshot with `[file] path [+]` / `[config] [RO]` panes), weather backdrop everywhere except the editor text area, Windows = custom title bar (D14 style), requirements tracked in `editor/docs/requirements.md`, icon next to/below the traffic lights is fine (one row preferred), **copy rss code, do not share or edit it** (2026-12-15).

## Copied from rss (no links, rss files untouched)
| what | from | copy |
|---|---|---|
| title bar | `rss/desk/MainWindow.axaml` (D14 pattern) | `ExtendClientAreaToDecorationsHint="{OnPlatform False, Windows=True, macOS=True}"`, `ExtendClientAreaTitleBarHeightHint`, `chrome:WindowDrawnDecorations.TitleBarDecorations`, `chrome:WindowDecorationProperties.ElementRole="TitleBar"` / `"User"`. |
| backdrop | `rss/desktop/WeatherBackdrop.cs` + `Scene`/`SceneLook`/`Map` of `rss/desktop/Weather.cs` | `desktop/WeatherBackdrop.cs` (namespace `EditorDesktop`; `SceneLook` trimmed to `Top, Bottom, Glow`; `SceneLook.Map(wwoCode, day)`). |
| mac icon | `rss/desk/MacAppIcon.cs` | `desktop/MacAppIcon.cs`, URI `avares://editor-desktop/Assets/icon.png`, called from `Opened`. |

## E10 icon
- `editor/desktop/Assets/make_icon.py` (stdlib only, `python3 -I editor/desktop/Assets/make_icon.py`) → `Assets/icon.png` 256×256 RGBA. D16 build (analytic shapes, 6×6 supersampling, radius 22 %, 8px margin) with tile `#F2A25C` (orange, user 2026-12-15) and letter `#2B211C`. Letter: tapered spine, three arms swelling into teardrop terminals (top longest, middle shortest, bottom flicks up), entry serif top-left. Tune shapes in `in_letter`.
- csproj `<AvaloniaResource Include="Assets/icon.png" />`; `Window.Icon="/Assets/icon.png"`.

## E13 title bar + menu
- Layout: root `DockPanel` gets a top `Border x:Name="TitleBar"` (ElementRole TitleBar), height = `OnPlatform` macOS 28 (native title bar height, so the traffic lights line up; D17 showed AppKit won't move them lower), Windows 36.
- Left inset: macOS 72px for the traffic lights; Windows 8px. Then the icon `Button` (22px image, ElementRole User, `Focusable=False`), then the window title `TextBlock` (centered in the bar, same text as `Title`). Windows right side: drawn min/max/close from `TitleBarDecorations`.
- Other OS: `ExtendClientArea` false → hide `TitleBar` (`OnPlatform` IsVisible).
- Menu: `ContextMenu`/`MenuFlyout` on the icon button, items = existing actions: 대시보드 (`ShowDashboard`), 파일 찾기 (`FindFiles`), 버퍼 찾기 (`FindBuffers`), 작업 디렉터리 설정 (`SetWorkingDirectory`), 세션 ▸ 저장/불러오기/삭제 (sessions.ai.md), 단축키 안내 (`OpenHelp`), 로그 창 (`ToggleLog`), 명령어 팔레트 (`ShowList(null, _commands)`). Show the shortcut as `InputGesture` text. After an item runs, focus returns to the editor (actions already do; verify).
- Keyboard: no new key to open the menu (palette covers it).

## E16 flat panes (replaces E12 frames, user 2026-12-15: "rim 말고 단순 구분", reference = RSS desktop columns)
- Grid `ColumnDefinitions="280,1,*,1,480"`, no outer margin. Panes: `DockPanel` sidebar / `EditorPane` / `LogPanel`; side panes `PaneBg` (translucent), editor `EditorBg` (opaque). 1px `Border.divider` (`PaneBorder`) in columns 1/3; `GridSplitter`s declared last with `Margin="-3,0"` so the hit area is 7px over the line. `LogDivider` hides with the log.
- Name tag = `Border.chip` docked top-left in each pane (`ChipBg` Light `#E6ECF5` / Dark `#2E3540`, radius 4, monospace 12). Text from `RefreshFrameTitles()`: `buffers ~/cwd`, `file <rel path> ●`, `dashboard`, `log`; tag word `Heading` SemiBold. No brackets, no focus rim (`.active` removed).
- Status line: flat `PaneBg` with a 1px top line.

## E18 one shared tint (user 2026-12-15: title bar vs pane brightness gap too large)
- Root `Panel`: `WeatherBackdrop` → one `Border Background="{DynamicResource ChromeTint}"` (Light `#94F3F5F9` tuned in E28 so backdrop waves/ripples show clearly while keeping dark text legible; Dark `#D91E1E1E`) → content. Title bar, sidebar, log, status line and the dashboard-mode editor pane are `Transparent`, so they show the same layer and continue each other. Only `EditorPane` (`EditorBg`) is opaque. `PaneBg` and `DarkVeil` are gone (this supersedes the PaneBg / dark-overlay notes in E14 and E16 above).

## E28 / E33 6 weather × 4 day-phase scenes (`core/WeatherArt.cs`, `desktop/WeatherService.cs`, `WeatherBackdrop.cs`, `ProbeWindow.Chrome.cs`)
- `DayPhase` (`Dawn, Day, Evening, Night`) in `EditorCore`: `WeatherArt.PhaseAt(now, sunrise, sunset)` computes `[sunrise - 60m, sunrise + 45m)` = `Dawn`, `[sunrise + 45m, sunset - 45m)` = `Day`, `[sunset - 45m, sunset + 60m)` = `Evening`, outside = `Night` (clock fallback `05:00–07:00`, `07:00–17:00`, `17:00–19:30`, else `Night`). Tested in `WeatherArtTests`.
- `MainWeather` keeps `TimeSpan? Sunrise, TimeSpan? Sunset` from `wttr.in` astronomy; `ProbeWindow.Chrome.cs` runs a 1-minute `DispatcherTimer` (`RefreshLivePhase`, paused while `_previewingScene`) so leaving the app open transitions phases automatically.
- `Scene(WeatherCondition Weather, DayPhase Phase)` (`Scene.All` = 24 scenes): `SceneLook` carries 3-stop sky (`Top, Mid, Bottom`), `Glow`, and badge accent trio per `(Weather, Phase)`; `GlowRight` uses `look.Mid` (`0x52` peak) and `GlowLeft` uses `look.Accent` (`0x42` peak).
- Composable layers in `WeatherBackdrop`: starfield (`_stars`: full + shooting star on `Clear+Night`, softer upper stars on `Night` clouds/snow/fog and `Dawn`/`Evening` twilight), phase celestial glow (`DrawAmbientCelestial`, low eastern sunrise on `Dawn`, high sun on `Day`, low western sunset on `Evening`, crescent moon on `Night`), plus weather layers (`Clouds`, slanted `_rainPens` + concentric `DrawRipples`, rotating 6-arm `DrawSnowflake`, watercolor fog ribbons, procedural forked `BuildLightningBolt`) tinted by `LayerPalette PaletteOf(Scene)`.
- Palette command "날씨 배경 미리보기" (`PreviewWeatherScene`) fuzzy-searches all 24 scenes in Korean or English (`Scene.SearchHint`) and resets to live weather.

## E29 / E30 / E33 editor & TOC sheet surface (`desktop/EditorSurfaceBackdrop.cs`, `ProbeWindow.axaml`, `ProbeWindow.Chrome.cs`)
- `EditorPane` and `TocPanel` host `<local:EditorSurfaceBackdrop IsHitTestVisible="False" />`; `ae:TextEditor` and `TextArea` use `Background="Transparent"` while `EditorPane` keeps `EditorBg` and its outer `BoxShadow`.
- `Border#EditorPane.dashboard local|EditorSurfaceBackdrop` sets `IsVisible="False"`, and the 40ms timer skips ticks when `!IsEffectivelyVisible`.
- Blends the 6 high-lightness/low-saturation daytime weather anchors (`LightDayWeather` / `DarkDayWeather`) with the active `DayPhase` tint (`Dawn` rosy-pearl, `Day` crisp neutral, `Evening` warm sunset apricot-rose, `Night` calm pale lavender; Dark theme obsidian equivalents) and draws 3 bottom-up radial diffusion blooms; `StickyTint` derives the sticky-scroll bar gradient from the same 24 palettes. Synced via `SetScene`.

## E15 weather badge
- Title bar: `StackPanel` [AppMenuButton, `WeatherBadge` Border(radius 10, padding 8,1, 1px)]. `ApplyWeatherScene(report, places[0].Name)` sets text `"{look.Icon} {place} · {label} · {temp:0}°"` (label = `SceneLook.Label` "밤" at night, else `WeatherArt.Name(FromWwo(code))`) and colors `AccentInk` / `AccentSoft` / `Accent` (restored in the copied `SceneLook`). Hidden until the first successful main fetch; a failed fetch keeps the last badge.

## E17 sidebar fold
- `<leader>e` (`HostLeaderSequences` "e"; no clash with hop W/w/l/P), palette "버퍼 목록 접기/펴기", icon menu item. `ToggleSidebar` keeps the splitter width; `SetSidebarFolded(bool)`: column width `RailWidth` 44 / `_sidebarWidth`, MinWidth 0 / 140, hides `BufferList`, `SidebarChip`, `SidebarSplitter`; shows `BufferRail`.
- `BufferRail`: ListBox of `SidebarRow` per buffer (open order; `Label` = relative path for the tooltip), 18px `PathIcon` + `●` corner dot when modified; selection = current; `Tapped` shared with `BufferList`.
- `Settings.SidebarFolded` (bool?) saved on `Closed`; `SidebarWidth` stores the unfolded width.

## E12 pane frames (superseded by E16, kept for history)
- Was: styles `Border.frame` / `.active` / `Border.frameTitle`, rounded 1px rims with the title chip on the top edge.
- Each pane = `Border` (`CornerRadius 6`, `BorderThickness 1`, `BorderBrush` = `PaneBorder` resource, `ClipToBounds`) with a title `Border` overlaid on the top edge (`Margin="10,-9,0,0"`, `Padding="4,0"`, monospace 12; `[tag]` in `Heading`, `[+]` in `Modified`). Panes: sidebar (title `[buffers] {cwd with ~}`; replaces `SidebarHeader`), editor (`[file] {relative path or [No Name]} [+]` when modified; dashboard shown → `[dashboard]`), log (`[log]`, buttons stay inside).
- Focus: the pane containing the focused element gets `PaneBorderActive` (= `Heading`). Track with `AddHandler(GotFocusEvent, …, handledEventsToo: true)` on each frame; editor is the usual one. Sidebar/log are not focusable today → effectively editor active unless palette/help open (then none). Keep it simple: active = editor frame when `Editor.TextArea.IsFocused`.
- Gaps: grid columns become `280,6,*,6,480`; splitters stay in columns 1/3 (transparent; hover highlight stays). Outer margin 6px around the grid, 6px above the status line.
- Resources (Light/Dark): `PaneBorder` `#C9CDD4`/`#3A3F47`, `PaneBg` (translucent for sidebar/log: `#B3FFFFFF`/`#B31E1E1E`), `EditorBg` opaque `#FFFFFF`/`#1E1E1E` (set `Editor.Background`).
- Update `ProbeWindow.Layout.cs` column constants if indices change (they don't with this layout) and `SidebarHeader` users in `ProbeWindow.Buffers.cs` (`RefreshBuffers` writes the frame title instead).

## E14 weather backdrop
- `<local:WeatherBackdrop x:Name="Backdrop" />` as the first child of a root `Panel` (behind title bar, frames, status line), then `DarkVeil` (`#99000000`, visible in the dark theme).
- Dashboard: `EditorFrame.Classes.Set("dashboard", …)` → frame background `PaneBg` and `ae|TextEditor` `Opacity 0` (editor keeps focus so `OnDashboardKey` still runs). `DashboardBg` resource removed.
- Scene: `ApplyWeatherScene(report)` after each dashboard fetch (`SceneLook.Map(main.WwoCode, main.Day)`; `MainWeather.Day` from wttr.in sunrise/sunset); before that and when the main place fails: `WeatherService.IsDaytimeByClock()` → Clear / Night.
- Window `Background="Transparent"` is not needed (the backdrop is opaque); transparency is inside: title bar, sidebar frame, log frame, status line, dashboard use translucent `PaneBg`; the editor frame uses opaque `EditorBg`. Dashboard: change `DashboardBg` to translucent so the scene shows through.
- Scene: from the dashboard fetch (`MainWeather.WwoCode`) → `RssDesktop.WeatherService.Map(code, day)`. Day: add `Sunrise`/`Sunset` (`weather[0].astronomy[0].sunrise/sunset`, "07:39 AM") to `MainWeather`; parse like `rss/desktop/Weather.cs` (`DateTime.TryParse` invariant). Fallback when no data: `Scene.Clear` by day, `Scene.Night` by night (07–18 rule).
- Refresh: the scene updates whenever a fetch completes (start-up and each dashboard open). Shortcut: no timer refresh; upgrade if the user keeps the app open for days.
- Dark theme: overlay a `Border` `Background="#99000000"` above the backdrop when `ActualThemeVariant == Dark` (open question in chrome.md; tune by eye).

## E38 keystroke-reactive ambient bottom-edge glow (`desktop/TypingGlowOverlay.cs`, `ProbeWindow.axaml`, `ProbeWindow.Chrome.cs`, `ProbeWindow.Typography.cs`, `ProbeWindow.Palette.cs`, `EditorBuffer.cs`)
- **Overlay**: `<local:TypingGlowOverlay x:Name="TypingGlow" IsHitTestVisible="False" />` placed as the last child of the root `Panel` in `ProbeWindow.axaml` (100% width, anchored at `y = Bounds.Height`, feathered strictly within the configurable bottom band `BandHeightFraction`, default `0.75` / `25–100%`, so no horizontal clipping edge appears). Never blocks input; no particles, bars, lanes, or flashes.
- **Blending decision**: pure Avalonia `RadialGradientBrush` alpha compositing (matching E29's no-SkSL decision) + smooth knee soft-cap compression (Light: `softCap=max(0.36, opacity*1.8), hardCap=max(0.54, opacity*2.5)`; Dark: `softCap=max(0.42, opacity*1.8), hardCap=max(0.62, opacity*2.5)`). Web canvas `lighter`/`screen` is intentionally avoided because it washes pastels invisible on the default Light theme.
- **Geometry & envelope**:
  - `rxFrac ∈ [0.38, 0.56]` of width (min `220px`), `ryFrac ∈ [0.36, 0.54]` of height (min `180px`, clamped `ry <= BandHeightFraction * h * 0.96`).
  - Independent scaling: `SpreadScale` (`0.5–3.5`), `HorizontalScale` (`0.5–3.0`), `VerticalScale` (`0.5–3.0`), `BandHeightFraction` (`0.25–1.00`).
  - Gradient stops: `0.00 -> a`, `0.35 -> a*0.45`, `0.70 -> a*0.12`, `1.00 -> 0`.
  - Attack: default `50ms` (`20–200ms`) cubic ease-out (`0.78x -> 0.85x`). Decay: default `650ms` (`200–2500ms`) cubic ease-out to `0` while expanding `0.85x -> 1.15x`.
  - Cadence reactivity: EMA of inter-keystroke interval (`idle reset > 1200ms`); boosts `peakAlpha` up to `+20%` (capped) and `ry` up to `+15%`.
- **Position**: `PhysicalKey` QWERTY map (`0.08–0.92`, `Key` fallback when `PhysicalKey.None`) + `±0.03` jitter clamped to `[0.04, 0.96]`. Optional `UseCaretPosition` translates `Editor.TextArea.Caret.Position` X via `GetVisualPosition - ScrollOffset` → `TranslatePoint(..., TypingGlow)`.
- **Color modes (`TypingGlowColorMode`, default `AnalogousDrift`)**:
  - `AnalogousDrift`: `_currentHue = (_currentHue + rand(-28, +28) + 360) % 360`, `s 65–78%`, `l 58–68%` (Dark) / `56–64%` (Light).
  - `LeftRightTemp`: `x` interpolated `195°` cyan/blue → `330°` violet/rose (`±7°` jitter).
  - `RandomPastel`: random hue, `s 60–70%`.
  - Semantic overrides (`SemanticKeys`, default `true`): `Enter` (`hue 38°, rx * 1.35`), `Backspace` (`hue 352°, decay * 0.78`), `Space` (`hue 205°, s 25%, l 78% Dark / 60% Light, rx * 1.50, alpha * 0.70`).
- **Performance & config**: max `22` simultaneous glows (drop oldest); `DispatcherTimer(16ms)` starts on `Trigger` and stops automatically when `_glows.Count == 0` (zero idle cost). `TypingGlowConfig` persisted in `Settings.TypingGlow`, edited live in `SettingsBox` (`ScrollViewer MaxHeight="560"` added), and toggled/switched from the palette.
- **Input hook**: window-level `KeyDownEvent` (`RoutingStrategies.Tunnel, handledEventsToo: true`); skips `Meta`/`Alt` command chords and modifier/function keys while reacting to normal typing, IME keys, and Vim `Ctrl` motions.

## Cross-OS
- `ExtendClientArea` only on Windows/macOS (`OnPlatform`), as in Desk. macOS icon via libobjc only under `OperatingSystem.IsMacOS()` (already in `MacAppIcon`). Paths none. Windows title bar untested in this session → say so.

## Verify
- `dotnet build editor/desktop` 0 warnings; `dotnet build rss/desk` still builds (MacAppIcon signature change).
- macOS run: icon in Dock, traffic lights aligned with the icon button, menu items work, frames + active border, backdrop visible behind sidebar/log/dashboard, not behind text; dark theme overlay.

## Not doing
`.ico`/`.icns`, backdrop color tuning UI, frame style settings, a key to open the icon menu.
