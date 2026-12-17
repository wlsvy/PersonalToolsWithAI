using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Styling;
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
                MenuItem("대시보드", ShowDashboard),
                MenuItem("파일 찾기 (Space ff)", FindFiles),
                MenuItem("버퍼 찾기 (Space fb)", FindBuffers),
                MenuItem("작업 디렉터리 설정 (Space cd)", SetWorkingDirectory),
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
                MenuItem($"명령어 팔레트 ({(OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl")}+Shift+P)", () => ShowList(null, _commands)),
            },
        };
        ActualThemeVariantChanged += (_, _) =>
        {
            RefreshFrameTitles();
            if (_current != null) RefreshBuffers();
        };
        SetScene(WeatherService.IsDaytimeByClock() ? Scene.Clear : Scene.Night); // until the first weather fetch
    }

    MenuItem MenuItem(string header, Action run)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => run();
        return item;
    }

    /// Backdrop scene and the title-bar weather badge from the dashboard's fetch; both keep their last state when the main place failed.
    void ApplyWeatherScene(WeatherReport report, string place)
    {
        if (report.Main is not { } main) return;
        var scene = SceneLook.Map(main.WwoCode, main.Day);
        var look = SceneLook.Of(scene);
        SetScene(scene);
        // Night says "밤" like Desk; otherwise the dashboard's own weather name (finer than the scene).
        var label = scene == Scene.Night ? look.Label : WeatherArt.Name(WeatherArt.FromWwo(main.WwoCode));
        WeatherBadgeText.Text = $"{look.Icon} {place} · {label} · {main.Temp:0}°";
        WeatherBadgeText.Foreground = new SolidColorBrush(look.AccentInk);
        WeatherBadge.Background = new SolidColorBrush(look.AccentSoft);
        WeatherBadge.BorderBrush = new SolidColorBrush(look.Accent);
        WeatherBadge.IsVisible = true;
    }

    /// Backdrop scene plus the two bottom-corner glows (E20, like Microsoft Loop's landing page): the scene's accent
    /// bottom-left, its luminous mid-sky color bottom-right, fading out toward the middle so the light tint stays calm.
    Scene _scene = Scene.Clear;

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

    /// Palette picker to preview each weather backdrop scene immediately without waiting for real weather changes.
    void PreviewWeatherScene()
    {
        var items = Enum.GetValues<Scene>().Select(s =>
        {
            var look = SceneLook.Of(s);
            return new PaletteCommand(
                () => $"{look.Icon}  {look.Label}",
                () =>
                {
                    SetScene(s);
                    Toast($"배경 미리보기: {look.Icon} {look.Label}");
                },
                s.ToString());
        }).ToList();
        if (_report?.Main is not null && _settings.WeatherPlaces is { Count: > 0 } places)
            items.Add(new(() => "↻  실제 날씨로 돌아가기", () =>
            {
                ApplyWeatherScene(_report, places[0].Name);
                Toast("실제 날씨 배경으로 돌아갔어요");
            }, "Reset live weather"));
        ShowList("날씨 배경 미리보기", items);
    }

    /// Pane headings like the RSS app's column titles: the name in bold, then a small muted detail
    /// ("Buffers  ~/cwd", "plan.md ●  editor/docs", "Dashboard").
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
}
