using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using EditorCore;

namespace EditorDesktop;

/// Window chrome (editor/docs/chrome.md): E icon menu in the title bar (E13), pane frame titles and the focus border (E12),
/// weather backdrop (E14). The app icon itself is Window.Icon plus MacAppIcon for the macOS Dock (E10).
public partial class ProbeWindow
{
    void InitChrome()
    {
        Opened += (_, _) => MacAppIcon.Apply();
        AppMenuButton.Flyout = new MenuFlyout
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            ItemsSource = new object[]
            {
                MenuItem("파일 찾기 (Space ff)", FindFiles),
                MenuItem("버퍼 찾기 (Space fb)", FindBuffers),
                MenuItem("작업 디렉터리 설정 (Space cd)", SetWorkingDirectory),
                MenuItem("특수문자 삽입 (Space su)", ShowSymbols),
                MenuItem("버퍼 목록 접기/펴기 (Space e)", ToggleSidebar),
                new MenuItem
                {
                    Header = "세션",
                    ItemsSource = new[]
                    {
                        MenuItem("저장 (Space ss)", SaveNamedSession),
                        MenuItem("불러오기 (Space sl)", LoadSessionCommand),
                        MenuItem("지우기 (Space sd)", DeleteSessionCommand),
                    },
                },
                new Separator(),
                MenuItem("글꼴 · 간격 설정", OpenSettings),
                MenuItem("단축키 안내 (F1)", OpenHelp),
                MenuItem("이미지 패널 열기/닫기", () => ToggleRightPanel(RightImages)),
                MenuItem("목차 패널 열기/닫기", () => ToggleRightPanel(RightToc)),
                MenuItem("디버그 로그 창 열기/닫기", () => ToggleRightPanel(RightLog)),
                MenuItem("AI 채팅 패널 열기/닫기 (Space ac)", ToggleChatPanel),
                MenuItem($"QuickChat ({(OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl")}+K)", OpenQuickChatSmart),
                MenuItem($"명령어 팔레트 ({(OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl")}+Shift+P)", () => ShowList(null, _commands)),
            },
        };
        ActualThemeVariantChanged += (_, _) =>
        {
            RefreshFrameTitles();
            if (_current != null) RefreshBuffers();
        };
        SetScene(new Scene(WeatherCondition.Clear, WeatherService.CurrentPhase())); // until the first weather fetch
        FetchWeatherScene();
        _phaseTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _phaseTimer.Tick += (_, _) => RefreshLivePhase();
        _phaseTimer.Start();
        Closed += (_, _) => _phaseTimer.Stop();
    }

    DispatcherTimer? _phaseTimer;
    WeatherReport? _report;
    int _weatherGeneration;
    bool _previewingScene;

    async void FetchWeatherScene()
    {
        var places = _settings.WeatherPlaces ?? [];
        if (places.Count == 0) return;
        var generation = ++_weatherGeneration;
        var report = await WeatherService.Fetch(places);
        if (generation != _weatherGeneration) return;
        _report = report;
        ApplyWeatherScene(report, places[0].Name);
    }

    MenuItem MenuItem(string header, Action run)
    {
        var item = new MenuItem { Header = header };
        // Run after the flyout has closed and handed focus back to the editor; Editor.TextArea.GotFocus dismisses overlays
        // (settings, help, palette), so opening one synchronously here got it closed again at once.
        item.Click += (_, _) => Dispatcher.UIThread.Post(run, DispatcherPriority.Background);
        return item;
    }

    /// Re-evaluates Dawn / Day / Evening / Night against the stored sunrise & sunset as time passes while the app stays open.
    void RefreshLivePhase()
    {
        if (_previewingScene) return;
        if (_report?.Main is { } main && _settings.WeatherPlaces is { Count: > 0 } places)
        {
            var next = SceneLook.Map(main.WwoCode, WeatherService.CurrentPhase(main));
            if (next != _scene) ApplyWeatherScene(_report, places[0].Name);
        }
        else
        {
            var fallback = new Scene(WeatherCondition.Clear, WeatherService.CurrentPhase());
            if (fallback != _scene) SetScene(fallback);
        }
    }

    /// Backdrop scene and the title-bar weather badge from the weather fetch; both keep their last state when the main place failed.
    void ApplyWeatherScene(WeatherReport report, string place)
    {
        if (report.Main is not { } main) return;
        _previewingScene = false;
        var phase = WeatherService.CurrentPhase(main);
        var scene = SceneLook.Map(main.WwoCode, phase);
        var look = SceneLook.Of(scene);
        SetScene(scene);
        var weatherName = WeatherArt.Name(WeatherArt.FromWwo(main.WwoCode));
        var label = phase == DayPhase.Day ? weatherName : $"{WeatherArt.PhaseName(phase)} {weatherName}";
        WeatherBadgeText.Text = $"{look.Icon} {place} · {label} · {main.Temp:0}°";
        WeatherBadgeText.Foreground = new SolidColorBrush(look.AccentInk);
        WeatherBadge.Background = new SolidColorBrush(look.AccentSoft);
        WeatherBadge.BorderBrush = new SolidColorBrush(look.Accent);
        WeatherBadge.IsVisible = true;
    }

    /// Backdrop scene plus the two bottom-corner glows (E20, like Microsoft Loop's landing page): the scene's accent
    /// bottom-left, its luminous mid-sky color bottom-right, fading out toward the middle so the light tint stays calm.
    Scene _scene = Scene.Default;

    /// Sticky-scroll header: the weather's tint as a soft left→right gradient, a little darker than the sheet.
    void TintSticky()
    {
        var (left, right) = EditorSurfaceBackdrop.StickyTint(_scene, ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark);
        StickyBar.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = { new GradientStop(left, 0), new GradientStop(right, 1) },
        };
    }

    void SetScene(Scene scene)
    {
        var look = SceneLook.Of(scene);
        Backdrop.Scene = scene;
        EditorSurface.Scene = scene;
        TocSurface.Scene = scene;
        _scene = scene;
        TintSticky();
        GlowLeft.Background = CornerGlow(look.Accent, 0, 0x42);
        GlowRight.Background = CornerGlow(look.Mid, 1, 0x52);
    }

    static RadialGradientBrush CornerGlow(Color c, double x, byte peakAlpha) => new()
    {
        Center = new RelativePoint(x, 1, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(x, 1, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.56, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.74, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(peakAlpha, c.R, c.G, c.B), 0),
            new GradientStop(Color.FromArgb((byte)(peakAlpha / 3), c.R, c.G, c.B), 0.52),
            new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1),
        },
    };

    /// Palette picker to preview all 24 (6 weather × 4 day-phase) scenes immediately without waiting for real weather changes.
    void PreviewWeatherScene()
    {
        var items = Scene.All.Select(s =>
        {
            var look = SceneLook.Of(s);
            return new PaletteCommand(
                () => $"{look.Icon}  {look.Label}",
                () =>
                {
                    _previewingScene = true;
                    SetScene(s);
                    Toast($"배경 미리보기: {look.Icon} {look.Label}");
                },
                s.SearchHint);
        }).ToList();
        items.Add(new(() => "↻  실제 날씨로 돌아가기", () =>
        {
            _previewingScene = false;
            if (_report?.Main is not null && _settings.WeatherPlaces is { Count: > 0 } places)
                ApplyWeatherScene(_report, places[0].Name);
            else
                SetScene(new Scene(WeatherCondition.Clear, WeatherService.CurrentPhase()));
            Toast("실제 날씨 배경으로 돌아갔어요");
        }, "Reset live weather"));
        ShowList("날씨 배경 미리보기 (6날씨 × 4시간대)", items);
    }

    /// Pane headings like the RSS app's column titles: the name in bold, then a small muted detail
    /// ("Buffers  ~/cwd", "plan.md ●  editor/docs").
    void RefreshFrameTitles()
    {
        SetTitle(SidebarTitle, "Buffers", Tilde(_cwd));
    }

    void SetTitle(TextBlock target, string name, string? detail, bool modified = false)
    {
        IBrush? Res(string key) => this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush brush ? brush : null;
        target.Inlines = [new Run(name)];
        if (modified) target.Inlines.Add(new Run(" ●") { Foreground = Res("Modified"), FontSize = 12 });
        if (!string.IsNullOrEmpty(detail))
            target.Inlines.Add(new Run("   " + detail) { Foreground = Res("Muted"), FontSize = 12, FontWeight = FontWeight.Medium });
    }

    static string Tilde(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return path.StartsWith(home, PathComparison) && (path.Length == home.Length || path[home.Length] == Path.DirectorySeparatorChar)
            ? "~" + path[home.Length..]
            : path;
    }

    // ---- E38 typing glow overlay (TypingGlowOverlay.cs)

    TypingGlowConfig TypingGlowConfig => _settings.TypingGlow ??= TypingGlowConfig.CreateDefault();

    void InitTypingGlow()
    {
        ApplyTypingGlow();
        // Tunnel + handledEventsToo: react to every typing keystroke across editor, search, chat, and palette.
        AddHandler(Avalonia.Input.InputElement.KeyDownEvent, OnTypingGlowKey, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    void ApplyTypingGlow()
    {
        TypingGlow.Config = TypingGlowConfig;
    }

    void OnTypingGlowKey(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (!TypingGlowConfig.Enabled) return;
        // Skip OS/app command chords (Cmd/Alt shortcuts); keep normal typing and Vim Ctrl motions responsive.
        if (e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Meta) || e.KeyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Alt)) return;
        double? caretX = TypingGlowConfig.UseCaretPosition ? CaretNormalizedX() : null;
        TypingGlow.Trigger(e, caretX);
    }

    double? CaretNormalizedX()
    {
        var w = TypingGlow.Bounds.Width;
        if (w <= 0) return null;
        var area = Editor.TextArea;
        if (!area.IsFocused || area.Document == null) return null;
        var view = area.TextView;
        var local = view.GetVisualPosition(area.Caret.Position, AvaloniaEdit.Rendering.VisualYPosition.LineTop) - view.ScrollOffset;
        return view.TranslatePoint(local, TypingGlow) is { } pt ? pt.X / w : null;
    }

    void ToggleTypingGlow()
    {
        TypingGlowConfig.Enabled = !TypingGlowConfig.Enabled;
        ApplyTypingGlow();
        TrySave(_settings.Save, "설정 저장");
        Toast(TypingGlowConfig.Enabled ? "타이핑 효과를 켰어요" : "타이핑 효과를 껐어요");
    }

    void PickTypingGlowColorMode()
    {
        var items = new List<PaletteCommand>
        {
            new(() => TypingGlowColorLabel(TypingGlowColorMode.AnalogousDrift), () => SetTypingGlowColorMode(TypingGlowColorMode.AnalogousDrift), "analogous drift hue"),
            new(() => TypingGlowColorLabel(TypingGlowColorMode.LeftRightTemp), () => SetTypingGlowColorMode(TypingGlowColorMode.LeftRightTemp), "left right temp cyan violet rose"),
            new(() => TypingGlowColorLabel(TypingGlowColorMode.RandomPastel), () => SetTypingGlowColorMode(TypingGlowColorMode.RandomPastel), "random pastel"),
        };
        ShowList("타이핑 효과 색상 모드", items);
    }

    void SetTypingGlowColorMode(TypingGlowColorMode mode)
    {
        TypingGlowConfig.ColorMode = mode;
        ApplyTypingGlow();
        TrySave(_settings.Save, "설정 저장");
        Toast($"타이핑 효과 색상: {TypingGlowColorLabel(mode)}");
    }

    static string TypingGlowColorLabel(TypingGlowColorMode mode) => mode switch
    {
        TypingGlowColorMode.LeftRightTemp => "좌우 온도 (시안→로즈)",
        TypingGlowColorMode.RandomPastel => "랜덤 파스텔",
        _ => "유사색 드리프트 (기본)",
    };
}
