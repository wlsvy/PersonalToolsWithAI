# Desk requirements log (AI) — since session 2026-12-10

요약: [requirements.md](requirements.md)

Desk = rss/desktop + gcal/desktop's GooglePage in one window. Add a new row with the next number under the matching topic; keep the human doc in sync. The page's own requirements: [gcal/docs/requirements.ai.md](../../../gcal/docs/requirements.ai.md).

## 1. Structure
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 1 | Merge into the rss client now, in a separate directory | done | `rss/desk/Desk.csproj` links `rss/desktop/*.cs` (minus `MainWindow.Keys.cs`) and gcal `GoogleApi.cs`, `GooglePage.axaml(.cs)`, `ShortcutGuide.axaml(.cs)`, `Backdrop.cs`; defines `DESK`; adds `Avalonia.Controls.ColorPicker` + Google.Apis packages. Copies only `MainWindow.axaml` and `MainWindow.Keys.cs` (calls `GoogleShortcut` first). Page created on first Google tab (it signs in on attach). `GooglePage.OpenLink` ← rss `OpenLink` (chosen browser/profile). `GoogleApi.SecretPath` also checks `<ancestor>/gcal/desktop/client_secret.json`. Copied files drift from rss/desktop: re-copy and re-apply (`TabRss`/`TabCalendar`/`TabMail`, `GoogleHost`/`ReadingArea`, `AcrylicLayers`, `RssGuide`, `BackdropCard`, backdrop theme entries, `GoogleShortcut`) when rss changes. Was gcal #24 (`rss/desktop-google`) |
| 4 | Rename to Desk | done | `rss/desktop-google` → `rss/desk`, `Desk.csproj`, AssemblyName `desk`, title and header `Desk`. Namespace stays `RssDesktop` (shared with the linked rss sources). Was gcal #27 |

## 2. Screen
| # | Requirement (user's words, condensed) | Status | Where |
|---|---|---|---|
| 2 | Clean Korean + Latin font, not too thin | done | Window `FontFamily="Pretendard, Malgun Gothic, Segoe UI" FontWeight="Medium"`; details in gcal #25 |
| 3 | Three top categories RSS / Calendar+Tasks / Gmail, Ctrl+Tab and Ctrl+Shift+Tab cycle | done | Header `ToggleButton` `TabRss`/`TabCalendar`/`TabMail` (Tag 0/1/2, `OnTab`); `MainWindow.Google.cs` `ShowTab(n)` swaps `ReadingArea`/`GoogleHost`, calls `GooglePage.ShowCategory`; `GoogleShortcut` runs before rss's modifier/TextBox check so Ctrl+Tab works while typing. `GooglePage.CategoryButtonsVisible = false`; `GooglePage.CategoryChanged` syncs tabs when the page's `1`/`2` switch. Replaced the `Google` toggle / `G` key. Was gcal #26 |
| 5 | Shortcut guide popup (gcal #20) in Desk too | done | RSS tab: header keyboard button `OnRssGuide` and `?` (no pending prefix) / `F1` toggle, `Esc` closes `g:ShortcutGuide x:Name="RssGuide"` (rows `RssShortcuts`, same keys as rss `ShortcutHelp`, plus `TabShortcuts`). rss's `?` → status-line help no longer fires (GoogleShortcut handles it first). Google tabs: page guide with `HostShortcuts = TabShortcuts` |
| 6 | Backdrop tuning (gcal #22) in Desk; RSS tab keeps the weather backdrop, Calendar/Tasks/Mail tabs use acrylic | done | `AcrylicLayers` (`BackdropBase`/`GlowCool`/`GlowWarm`, defaults copied into Desk's ThemeDictionaries) above `WeatherBackdrop`. Entering a Google tab (`UseAcrylic`): `InitBackdrop()` once, hide `Backdrop`, `TransparencyLevelHint` Mica/AcrylicBlur, `PlainLayer` only when unsupported. Back to RSS: hide layers and card, `ApplyBackground()` (rss restores weather or its own acrylic; in `auto` it re-fetches the weather). `BackdropCard` (copied from gcal window, top margin 64) opened by the page's palette button (`BackdropAction`), `Esc` closes. Looks shared with the gcal sample (`%LOCALAPPDATA%/gcal-desktop/backdrop.json`). Theme variant stays whatever the weather scene set. Known: rss's 30-min weather timer may re-show the scene under the wash while a Google tab is open (`ponytail:` note) |
| 7 | Drop the RSS mark next to the Desk title; icon on each tab (RSS / Calendar+Tasks / Gmail) | done | Header accent `Border` with the RSS canvas removed. Tabs hold `StackPanel` = 14px `PathIcon` (Material Design: rss, calendar_month, mail) + text |

## Verify
- `dotnet build rss/desk` and `dotnet build gcal/desktop`
- Manual: Ctrl+Tab cycles RSS → 일정·할 일 → 메일; backdrop switches weather ↔ acrylic; `?` opens the right guide per tab; palette card applies live on Google tabs.
