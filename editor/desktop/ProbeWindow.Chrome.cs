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
                MenuItem("단축키 안내 (F1)", OpenHelp),
                MenuItem("디버그 로그 창 열기/닫기", ToggleLog),
                MenuItem($"명령어 팔레트 ({(OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl")}+Shift+P)", () => ShowList(null, _commands)),
            },
        };
        ActualThemeVariantChanged += (_, _) => RefreshFrameTitles();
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
    /// bottom-left, its sky color bottom-right, fading out toward the middle so the light tint stays calm.
    void SetScene(Scene scene)
    {
        var look = SceneLook.Of(scene);
        Backdrop.Scene = scene;
        GlowLeft.Background = CornerGlow(look.Accent, 0);
        GlowRight.Background = CornerGlow(look.Top, 1);
    }

    static RadialGradientBrush CornerGlow(Color c, double x) => new()
    {
        Center = new RelativePoint(x, 1, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(x, 1, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(0.55, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(0.75, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(0x59, c.R, c.G, c.B), 0),
            new GradientStop(Color.FromArgb(0x1F, c.R, c.G, c.B), 0.5),
            new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1),
        },
    };

    /// Pane headings like the RSS app's column titles: the name in bold, then a small muted detail
    /// ("Buffers  ~/cwd", "plan.md ●  editor/docs", "Dashboard").
    void RefreshFrameTitles()
    {
        SetTitle(SidebarTitle, "Buffers", Tilde(_cwd));
        if (Dashboard.IsVisible) SetTitle(EditorTitle, "Dashboard", null);
        else if (_current is { } b)
            SetTitle(EditorTitle, b.Name, b.Path is { } p ? Path.GetDirectoryName(Relative(p)) : null, b.IsModified);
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
