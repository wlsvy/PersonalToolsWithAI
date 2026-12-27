# Requirements (Editor, AI)

요약: [requirements.md](requirements.md)

Rules for agents:
- Every editor request gets the next `E` number in `requirements.md` (human doc, 해요체) when it is handled; status updated when done. Design detail stays in the feature doc pair (`<feature>.md` / `.ai.md`), not here.
- `rss/docs/requirements.md` is R/G/D only; do not add editor items there (user decision 2026-12-14).
- E1–E9 were numbered retroactively on 2026-12-14.

| # | doc | status |
|---|---|---|
| E1–E2 | ime, vim | done |
| E3–E5 | workspace | done |
| E6, E8 | startup | done (E6 storage is now sessions/last.json, E11) |
| E7 | workspace (`<leader>cd`) | done |
| E9 | workspace (toast) | done |
| E10, E13, E14 | chrome | done 2026-12-15 (macOS run only; Windows title bar unverified) |
| E11 | sessions | done 2026-12-15 |
| E12 | chrome | superseded by E16 (rounded frames removed) |
| E15, E16, E17, E18 | chrome | done 2026-12-15 (E18: one shared `ChromeTint` layer over the backdrop — title bar, side panes, status, dashboard transparent; `PaneBg` and `DarkVeil` removed; weather badge; flat panes + corner name tags without brackets; `<leader>e` sidebar fold to icon rail) |
| E19 | chrome | done 2026-12-15: pane name tags (`Border.chip`, `ChipBg`) replaced by `TextBlock.paneTitle` (default font, 16 Bold, no background, like the RSS "Starred" column title); `SetTitle(target, name, detail, modified)` adds ` ●` (Modified) and a muted 12px detail (cwd with `~`, file's relative folder) |
| E20, E21, E22 | chrome | done 2026-12-15: `GlowLeft`/`GlowRight` Borders above `ChromeTint`, `RadialGradientBrush` centered on the bottom corners (RadiusX 0.56 / RadiusY 0.74, updated in E28 to `Accent` `0x42` / `Mid` `0x52`), set in `SetScene(scene)` with the backdrop; 1px `Border.divider` under `EditorTitle`; `EditorPane` is a `Border` with `BoxShadow "0 0 22 0 #40000000"` (25 %, user 2026-12-15) and `ZIndex 1` (splitters `ZIndex 2` so their 7px hit area stays on top), shadow `none` in `.dashboard` |
| E23 | images | done 2026-12-15 (`core/MarkdownImages.cs` + tests, `desktop/ImageCache.cs`, `desktop/ProbeWindow.Images.cs`; `Settings.LogVisible` replaced by `RightPanel`) |
| E24 | rendering | test version 2026-12-15 (headings, emphasis, inline code, code-block band, list markers, indent guides; no code highlighting) |
| E25 | rendering | done 2026-12-15 (link conceal + anti-conceal on caret / selected lines; `VimEngine.IsHidden` for hop) |
| E26 | rendering | done 2026-12-15 (`MarkdownModel.Hides` = LinkHidden or Marker; concealer picks the nearest span, spans are not sorted) |
| E27 | vim | done 2026-12-15 (`<C-d>/<C-u>`, j/k = gj/gk via `IVimBuffer.ScreenRow`, `<leader>vw` wrap toggle) |
| E28 | chrome | done 2026-12-15: Light-theme enriched `WeatherBackdrop` (3-stop sky gradients, flowing silk/aurora/mist/water/snowdrift waves, sunbeams+bokeh, 4-pt stars+shooting star, concentric raindrop ripples, rotating 6-arm snowflakes, forked lightning), `ChromeTint` Light `#94F3F5F9` + `Muted` `#6B7280`, `GlowRight` uses `look.Mid`, palette "날씨 배경 미리보기" (`PreviewWeatherScene`) |
| E29 | chrome | done 2026-12-15: `EditorSurfaceBackdrop` inside `EditorPane` (behind transparent `ae:TextEditor` + `TextArea`), bottom-up pearlescent metallic diffusion + 2-layer corner waves harmonized with `Scene` (pure Avalonia vector drawing; SkSL shader prototype rolled back per user), hidden in `.dashboard` and pauses when not visible |
| E30 | chrome | done 2026-12-15: `EditorSurfaceBackdrop` fills `pal.Base` per `Scene` (Light theme: low-saturation, high-lightness tints for readability — e.g. Night `#F5F2FB` pale lavender, Clear `#FFFDF7`, Rain `#F2F7FB`, Snow `#F4F8FD`, Clouds `#F5F7FA`, Fog `#F4F7F6`, Storm `#F4F2F9`; subtle dark-theme obsidian tints too) |
| E31 | chrome | done 2026-12-15: `ProbeWindow.Typography.cs` popup (`SettingsBox`, palette "글꼴 · 간격 설정" + app menu), live-apply + saved in `Settings` (`EditorFont/EditorFontSize/EditorLineHeight/EditorMargin` → `Editor.FontFamily/FontSize/Options.LineHeightFactor/Padding` (left/right); `EditorWeight/EditorItalic` → `Editor.FontWeight/FontStyle`; `UiWeight/UiItalic` → window `FontWeight/FontStyle` (default captured at start); `UiFont` → window `FontFamily`; `UiLetterSpacing` → runtime `Style` on `TextBlock.LetterSpacing`). AvaloniaEdit has no letter spacing → edit panel has none; system panels have no line spacing. Not verified at runtime |
| E32 | outline | done 2026-12-18: removed top-level heading `Border.divider` rows in `ProbeWindow.Outline.cs` (`RefreshOutline`) |
| E33 | chrome | done 2026-12-18: 6 weather conditions (`Clear, Clouds, Rain, Snow, Fog, Storm`) × 4 astronomical day phases (`Dawn, Day, Evening, Night`) = 24 scenes (`Scene(Weather, Phase)`), sunrise/sunset windows in `WeatherArt.PhaseAt` (`core`) + `MainWeather(Sunrise, Sunset)`, 1-min live phase timer & 24-item preview in `ProbeWindow.Chrome.cs`, phase-blended sheet/sticky tints in `EditorSurfaceBackdrop.cs` |
| E34 | rendering | done 2026-12-19: removed `MdH1Bg`…`MdH6Bg` full-width rainbow heading boxes; `MarkdownBackground.DrawHeadingChrome` draws a single-tone (`Heading`) left vertical pill bar graded by level width/alpha/inset (off-caret, where `MarkdownConcealer` collapses `## ` to uniform `"  "`) + left-to-right fading bottom divider on H1 (88% width) and H2 (68% width); revealed `#` glyphs take the same `Heading` hue (`MarkerAlpha`) |
| E35 | chat | done 2026-12-19: unified `/` and `?` `SearchBar` as a top-center overlay card (`Width 480`, `Margin 0,48,0,0`) matching `Palette` and `QuickChatBox`; removed `PlaceSearchBar()` |
| E36 | chat | done 2026-12-19: separate far-right `ChatPanel` (`Grid.Column 6`, coexists with Images/TOC/Log, width & open state saved in `Settings.ChatWidth/ChatVisible`), `LocalAgent.cs` (`claude` / `antigravity` CLI conversation-only runner with `CancellationToken`), opt-in context chips (`+현재 파일`, `+선택 영역`, `+파일`, `Space as`), multi-thread persistence in `Session.Chats/CurrentChatId`, whole-reply & per-code-block copy / single-Undo insert & replace (`ProbeWindow.Chat.cs`, `core/ChatSupport.cs` + tests) |
| E37 | chat | done 2026-12-19: top-center `QuickChatBox` (`Cmd/Ctrl+K`, `Space aa`, `Space ae`; `Tab` switches `Ask` ↔ `Edit`), auto-seeded repo `Config/snippets.md` + fuzzy snippet picker, single-Undo inline buffer edit (`UnwrapEditOutput`), and `[Chat에서 이어가기]` handoff (`ProbeWindow.QuickChat.cs`) |
| E38 | chrome | done 2026-12-28 (`desktop/TypingGlowOverlay.cs`, `ProbeWindow.axaml`, `ProbeWindow.Chrome.cs`, `ProbeWindow.Palette.cs`, `ProbeWindow.Typography.cs`, `EditorBuffer.cs`): window-wide `IsHitTestVisible=False` bottom-edge ambient glow (configurable `BandHeightFraction` default `0.75` / `25–100%`, wide elliptical radial gradients `rx 38–56% w`, `ry 36–54% h` clamped inside band, independent `SpreadScale`/`HorizontalScale`/`VerticalScale`, stops `0/0.35/0.70/1.00`, `peakAlpha` default `0.20` / `0.04–0.50` with soft-cap compression, QWERTY `PhysicalKey` `0.08–0.92 ±0.03` or optional caret X, modes `AnalogousDrift` / `LeftRightTemp` / `RandomPastel`, semantic `Enter`/`Backspace`/`Space` overrides, attack `50ms` (`20–200ms`) / cubic decay `650ms` (`200–2500ms`) expanding `0.85→1.15x`, cadence boost capped at `+20%`, max `22` glows, zero-idle `DispatcherTimer` stopped when empty). Persisted in `Settings.TypingGlow`. Pure Avalonia alpha compositing (no Skia additive blend) so Light theme never washes out to white |
