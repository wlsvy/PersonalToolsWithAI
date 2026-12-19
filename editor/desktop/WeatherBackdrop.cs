// Animated weather scene drawn behind the translucent chrome panels (E14, E28).
// Combines 6 weather conditions × 4 astronomical day phases (Dawn, Day, Evening, Night = 24 scenes)
// using pure Avalonia procedural vector geometry, multi-stop gradients, waves, ripples, snowflakes and lightning.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using EditorCore;

namespace EditorDesktop;

public enum WeatherCondition { Clear, Clouds, Rain, Snow, Fog, Storm }

public readonly record struct Scene(WeatherCondition Weather, DayPhase Phase)
{
    public static Scene Default => new(WeatherCondition.Clear, DayPhase.Day);

    public static readonly IReadOnlyList<Scene> All =
        Enum.GetValues<WeatherCondition>()
            .SelectMany(w => Enum.GetValues<DayPhase>().Select(p => new Scene(w, p)))
            .ToArray();

    public static string WeatherName(WeatherCondition w) => w switch
    {
        WeatherCondition.Clear => "맑음",
        WeatherCondition.Clouds => "흐림",
        WeatherCondition.Rain => "비",
        WeatherCondition.Snow => "눈",
        WeatherCondition.Fog => "안개",
        _ => "뇌우",
    };

    static string PhaseHint(DayPhase p) => p switch
    {
        DayPhase.Dawn => "Dawn sunrise morning 새벽 여명 일출 아침",
        DayPhase.Day => "Day daytime noon 낮 한낮 주간",
        DayPhase.Evening => "Evening sunset dusk twilight 저녁 노을 일몰 황혼",
        _ => "Night midnight moon star 밤 심야 달 별",
    };

    static string WeatherHint(WeatherCondition w) => w switch
    {
        WeatherCondition.Clear => "Clear sunny sky 맑음 해 쾌청",
        WeatherCondition.Clouds => "Clouds cloudy overcast 흐림 구름",
        WeatherCondition.Rain => "Rain rainy shower 비 소나기 우천",
        WeatherCondition.Snow => "Snow snowy winter 눈 함박눈 설원",
        WeatherCondition.Fog => "Fog foggy mist haze 안개 박무",
        _ => "Storm thunderstorm lightning 뇌우 폭풍 번개 천둥",
    };

    public string SearchHint => $"{PhaseHint(Phase)} {WeatherHint(Weather)}";
}

/// Label, icon, 3-stop sky gradient, atmospheric glow, and the accent trio (weather badge: border, fill, text).
public sealed record SceneLook(
    string Label, string Icon,
    Color Top, Color Mid, Color Bottom,
    Color Glow,
    Color Accent, Color AccentSoft, Color AccentInk)
{
    static Color C(uint argb) => Color.FromUInt32(argb);

    static string IconOf(Scene s) => (s.Weather, s.Phase) switch
    {
        (WeatherCondition.Clear, DayPhase.Night) => "☾",
        (WeatherCondition.Clear, DayPhase.Dawn) => "☼",
        (WeatherCondition.Clear, _) => "☀",
        (WeatherCondition.Clouds, _) => "☁",
        (WeatherCondition.Rain, _) => "☂",
        (WeatherCondition.Snow, _) => "❄",
        (WeatherCondition.Fog, _) => "≋",
        _ => "⚡",
    };

    static (Color Accent, Color Soft, Color Ink) BadgeOf(WeatherCondition w, DayPhase p) => (w, p) switch
    {
        // Dawn: rose-periwinkle & morning coral-indigo badges
        (WeatherCondition.Clear, DayPhase.Dawn) => (C(0xFFD9657E), C(0xFFFCE9EE), C(0xFF9E3550)),
        (WeatherCondition.Clouds, DayPhase.Dawn) => (C(0xFF7B6FA8), C(0xFFEDEAF7), C(0xFF4F447A)),
        (WeatherCondition.Rain, DayPhase.Dawn) => (C(0xFF5673A8), C(0xFFE5ECF8), C(0xFF344E80)),
        (WeatherCondition.Snow, DayPhase.Dawn) => (C(0xFF7D74B8), C(0xFFECEAF9), C(0xFF50468C)),
        (WeatherCondition.Fog, DayPhase.Dawn) => (C(0xFF6E7894), C(0xFFE9ECF3), C(0xFF46506B)),
        (WeatherCondition.Storm, DayPhase.Dawn) => (C(0xFF8058A8), C(0xFFEEE6F8), C(0xFF57357D)),

        // Day: crisp natural weather badges
        (WeatherCondition.Clear, DayPhase.Day) => (C(0xFFE8590C), C(0xFFFDECDF), C(0xFFB54208)),
        (WeatherCondition.Clouds, DayPhase.Day) => (C(0xFF4C6A92), C(0xFFE3E9F2), C(0xFF2F4A6E)),
        (WeatherCondition.Rain, DayPhase.Day) => (C(0xFF2F78B7), C(0xFFDCEAF6), C(0xFF1F5A8C)),
        (WeatherCondition.Snow, DayPhase.Day) => (C(0xFF3B82C4), C(0xFFE1EEF9), C(0xFF245F96)),
        (WeatherCondition.Fog, DayPhase.Day) => (C(0xFF536B6E), C(0xFFE6EEEC), C(0xFF384C4E)),
        (WeatherCondition.Storm, DayPhase.Day) => (C(0xFF6D4FD1), C(0xFFE9E3FA), C(0xFF4B33A3)),

        // Evening: warm sunset amber, copper-rose & dusk-plum badges
        (WeatherCondition.Clear, DayPhase.Evening) => (C(0xFFD94E34), C(0xFFFCE7E1), C(0xFF9E2F1B)),
        (WeatherCondition.Clouds, DayPhase.Evening) => (C(0xFFB55D5C), C(0xFFF9E8E7), C(0xFF823B3A)),
        (WeatherCondition.Rain, DayPhase.Evening) => (C(0xFF8F5878), C(0xFFF4E6EE), C(0xFF633751)),
        (WeatherCondition.Snow, DayPhase.Evening) => (C(0xFFB86482), C(0xFFF9E8EF), C(0xFF823D57)),
        (WeatherCondition.Fog, DayPhase.Evening) => (C(0xFF9C6B5E), C(0xFFF4EAE6), C(0xFF6E463B)),
        (WeatherCondition.Storm, DayPhase.Evening) => (C(0xFF8C467A), C(0xFFF3E4EF), C(0xFF612A53)),

        // Night: deep indigo, nocturne steel & twilight violet badges
        (WeatherCondition.Clear, DayPhase.Night) => (C(0xFF5B5BD6), C(0xFFE7E6FB), C(0xFF3E3AA8)),
        (WeatherCondition.Clouds, DayPhase.Night) => (C(0xFF545E99), C(0xFFE5E7F5), C(0xFF363F73)),
        (WeatherCondition.Rain, DayPhase.Night) => (C(0xFF3D5C99), C(0xFFE0E7F6), C(0xFF253E73)),
        (WeatherCondition.Snow, DayPhase.Night) => (C(0xFF4E65AD), C(0xFFE3E8F8), C(0xFF314482)),
        (WeatherCondition.Fog, DayPhase.Night) => (C(0xFF4A607A), C(0xFFE3E9F0), C(0xFF2F4259)),
        _ => (C(0xFF5945B5), C(0xFFE6E1F8), C(0xFF3C2B8A)),
    };

    static (Color Top, Color Mid, Color Bottom, Color Glow) SkyOf(WeatherCondition w, DayPhase p) => (w, p) switch
    {
        // 1. Clear
        (WeatherCondition.Clear, DayPhase.Dawn) => (C(0xFF48589E), C(0xFFC49AB8), C(0xFFFFE2C8), C(0xFFFFD8BA)),
        (WeatherCondition.Clear, DayPhase.Day) => (C(0xFF5CB2FA), C(0xFFAEE0FF), C(0xFFFFECD2), C(0xFFFFF2B0)),
        (WeatherCondition.Clear, DayPhase.Evening) => (C(0xFF483978), C(0xFFE27868), C(0xFFFFD39B), C(0xFFFFB27A)),
        (WeatherCondition.Clear, DayPhase.Night) => (C(0xFF323E88), C(0xFF7576C2), C(0xFFE0D6F5), C(0xFFFFF5D6)),

        // 2. Clouds
        (WeatherCondition.Clouds, DayPhase.Dawn) => (C(0xFF5A6A99), C(0xFFB8ABC9), C(0xFFF5E5E6), C(0xFFFFDFD4)),
        (WeatherCondition.Clouds, DayPhase.Day) => (C(0xFF7492B8), C(0xFFC1D5EC), C(0xFFEEF3F9), C(0xFFFFF6DE)),
        (WeatherCondition.Clouds, DayPhase.Evening) => (C(0xFF574878), C(0xFFC88078), C(0xFFF7DAC4), C(0xFFFFBE94)),
        (WeatherCondition.Clouds, DayPhase.Night) => (C(0xFF2F3966), C(0xFF6771A1), C(0xFFD2D5EB), C(0xFFE4E8FF)),

        // 3. Rain
        (WeatherCondition.Rain, DayPhase.Dawn) => (C(0xFF455D85), C(0xFF93A0BF), C(0xFFE6E3EE), C(0xFFF5D8E4)),
        (WeatherCondition.Rain, DayPhase.Day) => (C(0xFF4F759C), C(0xFF96BCD6), C(0xFFDFEEF8), C(0xFFD6F0FF)),
        (WeatherCondition.Rain, DayPhase.Evening) => (C(0xFF4A406E), C(0xFFB3767C), C(0xFFF0D4CA), C(0xFFFFB899)),
        (WeatherCondition.Rain, DayPhase.Night) => (C(0xFF243357), C(0xFF536994), C(0xFFC3D0E6), C(0xFFCDE0FF)),

        // 4. Snow
        (WeatherCondition.Snow, DayPhase.Dawn) => (C(0xFF566CA3), C(0xFFB6B9E0), C(0xFFF9EAF2), C(0xFFFFE3F0)),
        (WeatherCondition.Snow, DayPhase.Day) => (C(0xFF6790C2), C(0xFFBBD7F2), C(0xFFF2F7FE), C(0xFFE8F6FF)),
        (WeatherCondition.Snow, DayPhase.Evening) => (C(0xFF564A82), C(0xFFCE8A98), C(0xFFFAE3DD), C(0xFFFFC4B8)),
        (WeatherCondition.Snow, DayPhase.Night) => (C(0xFF2B376E), C(0xFF6576B0), C(0xFFD7DEF2), C(0xFFE2ECFF)),

        // 5. Fog
        (WeatherCondition.Fog, DayPhase.Dawn) => (C(0xFF5B7287), C(0xFFB5B5C7), C(0xFFF2E9EC), C(0xFFFFE8DF)),
        (WeatherCondition.Fog, DayPhase.Day) => (C(0xFF7A9699), C(0xFFB9CCC8), C(0xFFECF3F0), C(0xFFFFFDF2)),
        (WeatherCondition.Fog, DayPhase.Evening) => (C(0xFF625675), C(0xFFC2948A), C(0xFFF5E5DC), C(0xFFFFC9A8)),
        (WeatherCondition.Fog, DayPhase.Night) => (C(0xFF2E3F54), C(0xFF63768C), C(0xFFCFD8E3), C(0xFFDCE8F8)),

        // 6. Storm
        (WeatherCondition.Storm, DayPhase.Dawn) => (C(0xFF3A3F6E), C(0xFF8874A3), C(0xFFE2D3E4), C(0xFFF0D4F7)),
        (WeatherCondition.Storm, DayPhase.Day) => (C(0xFF4C487D), C(0xFF8B87BC), C(0xFFDDD9EE), C(0xFFE6DDFF)),
        (WeatherCondition.Storm, DayPhase.Evening) => (C(0xFF3B2B59), C(0xFF9E5C73), C(0xFFE8CCC4), C(0xFFFFB5C8)),
        _ => (C(0xFF1F1D45), C(0xFF4B477D), C(0xFFBCB9DC), C(0xFFD5D0FF)),
    };

    public static SceneLook Of(Scene s)
    {
        var (top, mid, bot, glow) = SkyOf(s.Weather, s.Phase);
        var (accent, soft, ink) = BadgeOf(s.Weather, s.Phase);
        var label = $"{WeatherArt.PhaseName(s.Phase)} · {Scene.WeatherName(s.Weather)}";
        return new(label, IconOf(s), top, mid, bot, glow, accent, soft, ink);
    }

    /// WWO weather code (wttr.in) + astronomical day phase → 24-combination scene.
    public static Scene Map(int code, DayPhase phase)
    {
        var weather = code switch
        {
            200 or 386 or 389 or 392 or 395 => WeatherCondition.Storm,
            179 or 182 or 185 or 227 or 230 or (>= 317 and <= 338) or 350 or (>= 362 and <= 377) => WeatherCondition.Snow,
            176 or 263 or 266 or 281 or 284 or (>= 293 and <= 314) or (>= 353 and <= 359) => WeatherCondition.Rain,
            143 or 248 or 260 => WeatherCondition.Fog,
            119 or 122 => WeatherCondition.Clouds,
            _ => WeatherCondition.Clear,
        };
        return new(weather, phase);
    }
}

public sealed class WeatherBackdrop : Control
{
    struct Particle { public double X, Y, Speed, Size, Phase, Spin; public int Bucket; }
    struct Star { public double X, Y, Size, Phase; public bool Sparkle; }
    struct Ripple { public double X, Y, Age, Life, MaxRadius; }
    struct ShootingStar { public double X, Y, Vx, Vy, Age, Life; public bool Active; }
    readonly record struct BoltSegment(Point A, Point B, double Width);

    readonly record struct LayerPalette(
        Color CloudBack, Color CloudFront,
        Color RibbonA, Color RibbonB,
        Color Wave1Top, Color Wave1Bot,
        Color Wave2Top, Color Wave2Bot,
        Color Wave3Top, Color Wave3Bot,
        Color Crest,
        Color RainStreak, Color RippleLight, Color RippleDeep,
        Color Mote);

    // Overlapping puffs forming one sculpted cloud: (dx, dy, radius) relative to cloud scale.
    static readonly (double X, double Y, double R)[] Puffs =
        [(-0.92, 0.16, 0.54), (-0.32, -0.22, 0.76), (0.38, -0.06, 0.66), (0.98, 0.2, 0.50), (0.02, 0.30, 0.72)];

    static readonly IBrush MoonBrush = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromRgb(255, 253, 242), 0),
            new GradientStop(Color.FromRgb(255, 239, 192), 1),
        },
    };

    readonly DispatcherTimer _timer = new();
    readonly Random _rng = new(7);
    Scene _scene = Scene.Default;
    SceneLook _look = SceneLook.Of(Scene.Default);
    LayerPalette _pal = PaletteOf(Scene.Default);
    Particle[] _particles = [];
    Star[] _stars = [];
    Ripple[] _ripples = [];
    ShootingStar _shooting;
    double _nextShoot = 2.6;
    List<BoltSegment> _bolt = [];
    double _boltOriginX = 0.6;
    double _nextLightning = 1.4;
    IPen[] _rainPens = [];
    IBrush[] _dotBrushes = [];
    IBrush[] _starBrushes = [];
    IPen _flakePen = new Pen(Brushes.White, 1.35, lineCap: PenLineCap.Round);
    IBrush _sky = Brushes.Transparent;
    double _t, _flash;

    public WeatherBackdrop()
    {
        _timer.Tick += (_, _) => Step(_timer.Interval.TotalSeconds);
        Scene = Scene.Default;
    }

    public Scene Scene
    {
        get => _scene;
        set
        {
            _scene = value;
            _look = SceneLook.Of(value);
            _pal = PaletteOf(value);
            _sky = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.22, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(_look.Top, 0),
                    new GradientStop(_look.Mid, 0.52),
                    new GradientStop(_look.Bottom, 1),
                },
            };
            _flash = 0;
            _bolt.Clear();
            _shooting = default;
            _nextShoot = 1.8;
            _nextLightning = 1.1;
            Seed();
            var fast = _scene.Weather is WeatherCondition.Rain or WeatherCondition.Storm or WeatherCondition.Snow
                       || _scene.Phase == DayPhase.Night;
            _timer.Interval = TimeSpan.FromMilliseconds(fast ? 33 : 40);
            InvalidateVisual();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

    /// Lighting-aware layer colors for each (Weather, Phase) combination.
    static LayerPalette PaletteOf(Scene s) => (s.Weather, s.Phase) switch
    {
        // ---- Clear
        (WeatherCondition.Clear, DayPhase.Dawn) => new(
            Rgb(245, 224, 232), Rgb(255, 240, 236),
            Rgb(255, 198, 210), Rgb(255, 226, 184),
            Rgb(246, 196, 206), Rgb(255, 234, 224),
            Rgb(255, 220, 204), Rgb(255, 245, 236),
            Rgb(255, 238, 228), Rgb(255, 250, 245),
            Rgb(255, 248, 242), Rgb(90, 120, 165), Colors.White, Rgb(120, 130, 180), Rgb(255, 228, 210)),
        (WeatherCondition.Clear, DayPhase.Day) => new(
            Rgb(236, 246, 255), Rgb(255, 253, 248),
            Rgb(255, 242, 196), Rgb(255, 212, 152),
            Rgb(255, 236, 194), Rgb(255, 248, 232),
            Rgb(255, 245, 222), Rgb(255, 252, 244),
            Rgb(255, 250, 238), Colors.White,
            Colors.White, Rgb(60, 110, 160), Colors.White, Rgb(80, 130, 180), Rgb(255, 242, 185)),
        (WeatherCondition.Clear, DayPhase.Evening) => new(
            Rgb(232, 166, 168), Rgb(255, 212, 186),
            Rgb(255, 164, 132), Rgb(255, 216, 146),
            Rgb(238, 154, 144), Rgb(255, 216, 186),
            Rgb(252, 192, 156), Rgb(255, 236, 212),
            Rgb(255, 220, 192), Rgb(255, 244, 228),
            Rgb(255, 238, 214), Rgb(130, 90, 120), Rgb(255, 232, 206), Rgb(150, 92, 112), Rgb(255, 210, 156)),
        (WeatherCondition.Clear, DayPhase.Night) => new(
            Rgb(132, 134, 196), Rgb(178, 176, 228),
            Rgb(74, 232, 214), Rgb(216, 146, 255),
            Rgb(142, 136, 214), Rgb(198, 186, 240),
            Rgb(180, 170, 232), Rgb(228, 220, 248),
            Rgb(206, 198, 244), Rgb(240, 236, 255),
            Rgb(238, 232, 255), Rgb(90, 100, 165), Rgb(236, 232, 255), Rgb(88, 86, 156), Rgb(235, 238, 255)),

        // ---- Clouds
        (WeatherCondition.Clouds, DayPhase.Dawn) => new(
            Rgb(196, 188, 218), Rgb(248, 232, 236),
            Rgb(240, 198, 214), Rgb(252, 224, 210),
            Rgb(198, 186, 216), Rgb(232, 220, 234),
            Rgb(226, 212, 228), Rgb(246, 236, 240),
            Rgb(244, 234, 238), Rgb(253, 247, 248),
            Rgb(255, 245, 246), Rgb(96, 110, 152), Colors.White, Rgb(112, 116, 156), Rgb(255, 232, 228)),
        (WeatherCondition.Clouds, DayPhase.Day) => new(
            Rgb(212, 224, 238), Colors.White,
            Rgb(214, 230, 246), Rgb(240, 246, 252),
            Rgb(196, 214, 234), Rgb(226, 236, 246),
            Rgb(224, 235, 246), Rgb(242, 247, 252),
            Rgb(245, 249, 253), Colors.White,
            Colors.White, Rgb(76, 112, 154), Colors.White, Rgb(96, 128, 166), Rgb(255, 252, 240)),
        (WeatherCondition.Clouds, DayPhase.Evening) => new(
            Rgb(178, 138, 158), Rgb(246, 204, 190),
            Rgb(236, 162, 148), Rgb(252, 208, 172),
            Rgb(188, 142, 156), Rgb(230, 192, 186),
            Rgb(218, 176, 174), Rgb(246, 220, 206),
            Rgb(242, 214, 200), Rgb(253, 238, 228),
            Rgb(255, 236, 218), Rgb(126, 92, 116), Rgb(255, 232, 214), Rgb(138, 96, 112), Rgb(255, 216, 182)),
        (WeatherCondition.Clouds, DayPhase.Night) => new(
            Rgb(112, 122, 168), Rgb(168, 178, 216),
            Rgb(138, 150, 206), Rgb(186, 192, 232),
            Rgb(118, 128, 176), Rgb(166, 174, 212),
            Rgb(148, 158, 202), Rgb(196, 202, 232),
            Rgb(182, 190, 224), Rgb(220, 224, 244),
            Rgb(228, 234, 255), Rgb(78, 94, 144), Rgb(226, 232, 255), Rgb(76, 88, 138), Rgb(226, 234, 255)),

        // ---- Rain
        (WeatherCondition.Rain, DayPhase.Dawn) => new(
            Rgb(138, 148, 182), Rgb(186, 182, 208),
            Rgb(206, 192, 224), Rgb(236, 218, 232),
            Rgb(136, 150, 190), Rgb(192, 196, 222),
            Rgb(172, 180, 212), Rgb(224, 222, 238),
            Rgb(204, 206, 230), Rgb(240, 236, 246),
            Rgb(246, 238, 250), Rgb(76, 98, 146), Rgb(252, 238, 248), Rgb(92, 108, 158), Rgb(245, 228, 240)),
        (WeatherCondition.Rain, DayPhase.Day) => new(
            Rgb(132, 158, 184), Rgb(148, 174, 198),
            Rgb(188, 224, 244), Rgb(222, 242, 252),
            Rgb(124, 176, 212), Rgb(180, 216, 238),
            Rgb(164, 206, 232), Rgb(218, 238, 250),
            Rgb(198, 226, 244), Rgb(238, 248, 254),
            Rgb(236, 249, 255), Rgb(46, 96, 146), Colors.White, Rgb(74, 132, 178), Rgb(225, 244, 255)),
        (WeatherCondition.Rain, DayPhase.Evening) => new(
            Rgb(136, 104, 134), Rgb(182, 136, 148),
            Rgb(222, 166, 168), Rgb(246, 204, 186),
            Rgb(148, 112, 142), Rgb(204, 166, 174),
            Rgb(186, 144, 156), Rgb(234, 202, 196),
            Rgb(214, 182, 184), Rgb(246, 224, 216),
            Rgb(255, 230, 214), Rgb(118, 78, 112), Rgb(255, 228, 206), Rgb(128, 82, 112), Rgb(255, 212, 190)),
        (WeatherCondition.Rain, DayPhase.Night) => new(
            Rgb(78, 96, 136), Rgb(104, 124, 166),
            Rgb(122, 152, 198), Rgb(164, 188, 226),
            Rgb(78, 104, 152), Rgb(132, 158, 200),
            Rgb(112, 138, 184), Rgb(172, 194, 226),
            Rgb(148, 172, 212), Rgb(204, 218, 240),
            Rgb(214, 232, 255), Rgb(56, 86, 142), Rgb(220, 236, 255), Rgb(52, 82, 136), Rgb(206, 226, 255)),

        // ---- Snow
        (WeatherCondition.Snow, DayPhase.Dawn) => new(
            Rgb(206, 204, 234), Rgb(244, 232, 244),
            Rgb(226, 212, 246), Rgb(252, 226, 240),
            Rgb(192, 194, 230), Rgb(232, 226, 244),
            Rgb(224, 220, 242), Rgb(248, 240, 250),
            Rgb(246, 240, 250), Rgb(255, 250, 254),
            Colors.White, Rgb(92, 108, 156), Colors.White, Rgb(118, 122, 168), Colors.White),
        (WeatherCondition.Snow, DayPhase.Day) => new(
            Rgb(214, 228, 244), Rgb(236, 244, 252),
            Rgb(204, 238, 255), Rgb(238, 224, 255),
            Rgb(188, 214, 240), Rgb(228, 240, 252),
            Rgb(224, 238, 252), Rgb(246, 250, 255),
            Rgb(246, 250, 255), Colors.White,
            Colors.White, Rgb(68, 112, 158), Colors.White, Rgb(98, 138, 178), Colors.White),
        (WeatherCondition.Snow, DayPhase.Evening) => new(
            Rgb(192, 154, 182), Rgb(244, 210, 214),
            Rgb(236, 184, 202), Rgb(254, 218, 204),
            Rgb(198, 160, 186), Rgb(236, 208, 214),
            Rgb(228, 196, 206), Rgb(250, 230, 228),
            Rgb(246, 224, 224), Rgb(255, 244, 240),
            Rgb(255, 245, 240), Rgb(122, 88, 118), Colors.White, Rgb(142, 102, 128), Rgb(255, 244, 240)),
        (WeatherCondition.Snow, DayPhase.Night) => new(
            Rgb(118, 132, 184), Rgb(164, 178, 224),
            Rgb(148, 168, 228), Rgb(196, 204, 246),
            Rgb(122, 138, 192), Rgb(176, 188, 228),
            Rgb(158, 172, 218), Rgb(208, 218, 244),
            Rgb(196, 206, 238), Rgb(232, 238, 252),
            Rgb(240, 246, 255), Rgb(70, 90, 148), Colors.White, Rgb(78, 96, 152), Colors.White),

        // ---- Fog
        (WeatherCondition.Fog, DayPhase.Dawn) => new(
            Rgb(204, 204, 222), Rgb(238, 230, 236),
            Rgb(224, 220, 236), Rgb(250, 236, 240),
            Rgb(202, 204, 222), Rgb(234, 228, 236),
            Rgb(226, 222, 234), Rgb(246, 240, 244),
            Rgb(242, 238, 244), Rgb(253, 249, 251),
            Rgb(255, 248, 250), Rgb(96, 108, 132), Colors.White, Rgb(112, 118, 142), Rgb(255, 240, 244)),
        (WeatherCondition.Fog, DayPhase.Day) => new(
            Rgb(208, 226, 222), Rgb(236, 246, 242),
            Rgb(216, 234, 228), Rgb(248, 252, 250),
            Rgb(216, 232, 228), Rgb(238, 246, 244),
            Rgb(236, 244, 242), Rgb(248, 252, 250),
            Rgb(246, 251, 249), Colors.White,
            Colors.White, Rgb(88, 114, 114), Colors.White, Rgb(106, 130, 128), Rgb(245, 252, 250)),
        (WeatherCondition.Fog, DayPhase.Evening) => new(
            Rgb(186, 158, 166), Rgb(236, 208, 198),
            Rgb(226, 190, 184), Rgb(250, 224, 208),
            Rgb(196, 166, 168), Rgb(234, 210, 202),
            Rgb(224, 198, 192), Rgb(246, 230, 220),
            Rgb(240, 222, 214), Rgb(253, 242, 234),
            Rgb(255, 240, 228), Rgb(122, 96, 98), Rgb(255, 234, 220), Rgb(134, 102, 100), Rgb(255, 228, 208)),
        (WeatherCondition.Fog, DayPhase.Night) => new(
            Rgb(108, 126, 148), Rgb(154, 170, 190),
            Rgb(142, 162, 186), Rgb(188, 202, 220),
            Rgb(118, 136, 158), Rgb(166, 182, 200),
            Rgb(152, 168, 188), Rgb(196, 208, 224),
            Rgb(182, 196, 214), Rgb(220, 228, 238),
            Rgb(228, 238, 248), Rgb(70, 88, 112), Rgb(224, 236, 248), Rgb(74, 92, 116), Rgb(220, 234, 248)),

        // ---- Storm
        (WeatherCondition.Storm, DayPhase.Dawn) => new(
            Rgb(96, 88, 136), Rgb(138, 118, 162),
            Rgb(186, 158, 208), Rgb(232, 198, 224),
            Rgb(116, 104, 154), Rgb(178, 162, 202),
            Rgb(158, 144, 190), Rgb(216, 202, 228),
            Rgb(196, 182, 218), Rgb(238, 228, 244),
            Rgb(244, 230, 252), Rgb(86, 76, 132), Rgb(248, 234, 252), Rgb(106, 88, 152), Rgb(244, 224, 250)),
        (WeatherCondition.Storm, DayPhase.Day) => new(
            Rgb(88, 84, 132), Rgb(108, 104, 152),
            Rgb(186, 178, 232), Rgb(226, 222, 248),
            Rgb(118, 114, 168), Rgb(176, 172, 216),
            Rgb(162, 158, 208), Rgb(216, 212, 238),
            Rgb(196, 192, 228), Rgb(236, 234, 248),
            Rgb(236, 232, 255), Rgb(72, 76, 132), Rgb(245, 242, 255), Rgb(102, 96, 158), Rgb(235, 230, 255)),
        (WeatherCondition.Storm, DayPhase.Evening) => new(
            Rgb(96, 68, 112), Rgb(138, 92, 126),
            Rgb(204, 138, 172), Rgb(242, 186, 186),
            Rgb(122, 86, 128), Rgb(186, 144, 168),
            Rgb(166, 124, 154), Rgb(224, 186, 194),
            Rgb(202, 164, 182), Rgb(242, 214, 214),
            Rgb(255, 224, 224), Rgb(106, 68, 112), Rgb(255, 224, 226), Rgb(124, 76, 118), Rgb(255, 208, 216)),
        _ => new( // Storm + Night
            Rgb(58, 56, 102), Rgb(82, 80, 132),
            Rgb(124, 132, 204), Rgb(176, 182, 236),
            Rgb(74, 74, 128), Rgb(128, 128, 182),
            Rgb(110, 110, 166), Rgb(168, 168, 214),
            Rgb(146, 146, 198), Rgb(202, 202, 236),
            Rgb(218, 224, 255), Rgb(58, 66, 126), Rgb(224, 232, 255), Rgb(68, 72, 136), Rgb(216, 224, 255)),
    };

    void Seed()
    {
        var count = _scene.Weather switch
        {
            WeatherCondition.Rain => 185,
            WeatherCondition.Storm => 225,
            WeatherCondition.Snow => 150,
            WeatherCondition.Clear => _scene.Phase == DayPhase.Night ? 0 : 42,
            WeatherCondition.Fog => 34,
            _ => 0,
        };
        _particles = new Particle[count];
        for (var i = 0; i < count; i++)
        {
            var bucket = _rng.Next(3);
            _particles[i] = new Particle
            {
                X = _rng.NextDouble(),
                Y = _rng.NextDouble(),
                Phase = _rng.NextDouble() * Math.Tau,
                Spin = (_rng.NextDouble() - 0.5) * 1.1,
                Bucket = bucket,
                Speed = _scene.Weather switch
                {
                    WeatherCondition.Snow => 0.025 + _rng.NextDouble() * 0.048,
                    WeatherCondition.Clear or WeatherCondition.Fog => 0.010 + _rng.NextDouble() * 0.018,
                    WeatherCondition.Storm => 1.15 + _rng.NextDouble() * 0.75,
                    _ => 0.85 + _rng.NextDouble() * 0.65,
                },
                Size = _scene.Weather switch
                {
                    WeatherCondition.Snow => bucket == 2 ? 4.2 + _rng.NextDouble() * 3.2 : 1.4 + _rng.NextDouble() * 2.6,
                    WeatherCondition.Clear => 1.4 + _rng.NextDouble() * 2.4,
                    WeatherCondition.Fog => 1.8 + _rng.NextDouble() * 2.8,
                    WeatherCondition.Storm => 18 + _rng.NextDouble() * 26,
                    _ => 14 + _rng.NextDouble() * 22,
                },
            };
        }

        // Stars appear strongly on clear nights, softly through clouds/snow/fog at night, and faintly in upper dawn/dusk skies.
        var starCount = (_scene.Weather, _scene.Phase) switch
        {
            (WeatherCondition.Clear, DayPhase.Night) => 105,
            (WeatherCondition.Clouds or WeatherCondition.Snow or WeatherCondition.Fog, DayPhase.Night) => 42,
            (WeatherCondition.Rain or WeatherCondition.Storm, DayPhase.Night) => 14,
            (WeatherCondition.Clear, DayPhase.Dawn or DayPhase.Evening) => 26,
            (WeatherCondition.Clouds or WeatherCondition.Snow or WeatherCondition.Fog, DayPhase.Dawn or DayPhase.Evening) => 14,
            _ => 0,
        };
        _stars = new Star[starCount];
        var maxStarY = _scene.Phase == DayPhase.Night && _scene.Weather == WeatherCondition.Clear ? 0.62 : 0.34;
        var sparkles = _scene.Phase == DayPhase.Night ? (_scene.Weather == WeatherCondition.Clear ? 12 : 4) : 2;
        for (var i = 0; i < starCount; i++)
        {
            _stars[i] = new Star
            {
                X = _rng.NextDouble(),
                Y = _rng.NextDouble() * maxStarY,
                Phase = _rng.NextDouble() * Math.Tau,
                Sparkle = i < sparkles,
                Size = i < sparkles ? 2.4 + _rng.NextDouble() * 1.9 : 0.7 + _rng.NextDouble() * 1.25,
            };
        }

        var rippleCount = _scene.Weather switch { WeatherCondition.Rain => 18, WeatherCondition.Storm => 22, _ => 0 };
        _ripples = new Ripple[rippleCount];
        for (var i = 0; i < rippleCount; i++) _ripples[i] = NewRipple(staggered: true);

        var rc = _pal.RainStreak;
        _rainPens =
        [
            new Pen(new SolidColorBrush(Color.FromArgb(68, rc.R, rc.G, rc.B)), 1.0, lineCap: PenLineCap.Round),
            new Pen(new SolidColorBrush(Color.FromArgb(120, rc.R, rc.G, rc.B)), 1.25, lineCap: PenLineCap.Round),
            new Pen(new SolidColorBrush(Color.FromArgb(182, (byte)Math.Min(255, rc.R + 36), (byte)Math.Min(255, rc.G + 42), (byte)Math.Min(255, rc.B + 46))), 1.5, lineCap: PenLineCap.Round),
        ];

        var mc = _pal.Mote;
        _dotBrushes = _scene.Weather == WeatherCondition.Snow
            ? [
                new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)),
                new SolidColorBrush(Color.FromArgb(205, 255, 255, 255)),
                new SolidColorBrush(Color.FromArgb(250, 255, 255, 255)),
            ]
            : [
                new SolidColorBrush(Color.FromArgb(85, mc.R, mc.G, mc.B)),
                new SolidColorBrush(Color.FromArgb(140, mc.R, mc.G, mc.B)),
                new SolidColorBrush(Color.FromArgb(205, (byte)Math.Min(255, mc.R + 15), (byte)Math.Min(255, mc.G + 15), (byte)Math.Min(255, mc.B + 15))),
            ];

        var starAlpha = _scene.Phase == DayPhase.Night ? 1.0 : 0.55;
        _starBrushes =
        [
            new SolidColorBrush(A(Colors.White, 0.45 * starAlpha)),
            new SolidColorBrush(A(Colors.White, 0.72 * starAlpha)),
            new SolidColorBrush(A(Colors.White, 0.95 * starAlpha)),
        ];
        _flakePen = new Pen(new SolidColorBrush(Color.FromArgb(234, 255, 255, 255)), 1.25, lineCap: PenLineCap.Round);
    }

    Ripple NewRipple(bool staggered)
    {
        var life = _scene.Weather == WeatherCondition.Storm ? 0.9 + _rng.NextDouble() * 0.7 : 1.2 + _rng.NextDouble() * 1.1;
        return new Ripple
        {
            X = 0.04 + _rng.NextDouble() * 0.92,
            Y = 0.81 + _rng.NextDouble() * 0.17,
            Life = life,
            Age = staggered ? _rng.NextDouble() * life : 0,
            MaxRadius = 26 + _rng.NextDouble() * 44,
        };
    }

    void Step(double dt)
    {
        _t += dt;
        var windSlope = _scene.Weather == WeatherCondition.Storm ? 0.22 : 0.13;
        for (var i = 0; i < _particles.Length; i++)
        {
            ref var p = ref _particles[i];
            switch (_scene.Weather)
            {
                case WeatherCondition.Rain or WeatherCondition.Storm:
                    var speed = p.Speed * dt * (0.72 + p.Bucket * 0.26);
                    p.Y += speed;
                    p.X += speed * windSlope;
                    if (p.Y > 1.05 || p.X > 1.12)
                    {
                        p.Y = -0.05;
                        p.X = _rng.NextDouble() * 1.15 - 0.15;
                    }
                    break;
                case WeatherCondition.Snow:
                    p.Y += p.Speed * dt * (0.62 + p.Bucket * 0.30);
                    p.X += Math.Sin(_t * 0.9 + p.Phase) * 0.00075 + 0.00018;
                    if (p.Y > 1.05) { p.Y = -0.05; p.X = _rng.NextDouble(); }
                    if (p.X > 1.05) p.X = -0.05;
                    break;
                case WeatherCondition.Clear:
                    p.Y -= p.Speed * dt;
                    p.X += Math.Sin(_t * 0.65 + p.Phase) * 0.00045;
                    if (p.Y < -0.05) { p.Y = 1.05; p.X = _rng.NextDouble(); }
                    break;
                case WeatherCondition.Fog:
                    p.X += p.Speed * dt * 0.65;
                    p.Y += Math.Sin(_t * 0.5 + p.Phase) * 0.0003;
                    if (p.X > 1.05) { p.X = -0.05; p.Y = _rng.NextDouble(); }
                    break;
            }
        }

        for (var i = 0; i < _ripples.Length; i++)
        {
            _ripples[i].Age += dt;
            if (_ripples[i].Age >= _ripples[i].Life) _ripples[i] = NewRipple(staggered: false);
        }

        if (_scene is { Weather: WeatherCondition.Clear, Phase: DayPhase.Night })
        {
            if (_shooting.Active)
            {
                _shooting.Age += dt;
                _shooting.X += _shooting.Vx * dt;
                _shooting.Y += _shooting.Vy * dt;
                if (_shooting.Age >= _shooting.Life) _shooting.Active = false;
            }
            else
            {
                _nextShoot -= dt;
                if (_nextShoot <= 0)
                {
                    _shooting = new ShootingStar
                    {
                        X = 0.25 + _rng.NextDouble() * 0.65,
                        Y = 0.04 + _rng.NextDouble() * 0.20,
                        Vx = -0.42 - _rng.NextDouble() * 0.18,
                        Vy = 0.16 + _rng.NextDouble() * 0.10,
                        Age = 0,
                        Life = 0.72 + _rng.NextDouble() * 0.28,
                        Active = true,
                    };
                    _nextShoot = 4.2 + _rng.NextDouble() * 4.5;
                }
            }
        }

        if (_scene.Weather == WeatherCondition.Storm)
        {
            _nextLightning -= dt;
            if (_nextLightning <= 0)
            {
                _flash = 1.0;
                _boltOriginX = 0.22 + _rng.NextDouble() * 0.66;
                BuildLightningBolt(_boltOriginX);
                _nextLightning = 2.8 + _rng.NextDouble() * 4.5;
            }
            _flash *= 0.87;
            if (_flash < 0.015) { _flash = 0; _bolt.Clear(); }
        }

        InvalidateVisual();
    }

    void BuildLightningBolt(double startX)
    {
        _bolt.Clear();
        var x = startX;
        var y = 0.02;
        for (var i = 0; i < 10; i++)
        {
            var nx = Math.Clamp(x + (_rng.NextDouble() - 0.5) * 0.055, 0.05, 0.95);
            var ny = y + 0.048 + _rng.NextDouble() * 0.025;
            var w = 3.0 - i * 0.22;
            _bolt.Add(new BoltSegment(new Point(x, y), new Point(nx, ny), Math.Max(1.0, w)));

            if (i is >= 2 and <= 6 && _rng.NextDouble() < 0.55)
            {
                var dir = _rng.NextDouble() < 0.5 ? -1 : 1;
                var (fx, fy) = (nx, ny);
                for (var f = 0; f < 3; f++)
                {
                    var fnx = Math.Clamp(fx + dir * (0.018 + _rng.NextDouble() * 0.028), 0.02, 0.98);
                    var fny = fy + 0.032 + _rng.NextDouble() * 0.022;
                    _bolt.Add(new BoltSegment(new Point(fx, fy), new Point(fnx, fny), Math.Max(0.8, w * (0.6 - f * 0.14))));
                    (fx, fy) = (fnx, fny);
                }
            }
            (x, y) = (nx, ny);
        }
    }

    public override void Render(DrawingContext ctx)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0) return;

        ctx.DrawRectangle(_sky, null, new Rect(0, 0, w, h));
        var m = Math.Max(w, h);
        var (cx, cy) = (Math.Min(155, w * 0.14), Math.Min(150, h * 0.21));

        DrawStars(ctx, w, h);

        switch (_scene.Weather)
        {
            case WeatherCondition.Clear: RenderClear(ctx, w, h, m, cx, cy); break;
            case WeatherCondition.Clouds: RenderClouds(ctx, w, h, m, cx, cy); break;
            case WeatherCondition.Rain: RenderRain(ctx, w, h, m, cx, cy); break;
            case WeatherCondition.Snow: RenderSnow(ctx, w, h, m, cx, cy); break;
            case WeatherCondition.Fog: RenderFog(ctx, w, h, m, cx, cy); break;
            case WeatherCondition.Storm: RenderStorm(ctx, w, h, m, cx, cy); break;
        }
    }

    void DrawStars(DrawingContext ctx, double w, double h)
    {
        if (_stars.Length == 0) return;
        var alphaScale = _scene.Phase == DayPhase.Night
            ? (_scene.Weather == WeatherCondition.Clear ? 1.0 : 0.65)
            : 0.48;
        foreach (var s in _stars)
        {
            var sx = s.X * w;
            var sy = s.Y * h;
            var twinkle = 0.45 + 0.55 * Math.Sin(_t * 1.7 + s.Phase);
            if (s.Sparkle)
            {
                DrawSparkleStar(ctx, sx, sy, s.Size * (0.85 + 0.35 * twinkle), twinkle * alphaScale);
            }
            else
            {
                var bucket = Math.Clamp((int)(twinkle * 2.99), 0, 2);
                ctx.DrawEllipse(_starBrushes[bucket], null, new Point(sx, sy), s.Size, s.Size);
            }
        }
    }

    /// Ambient dawn / day / evening / night celestial glow behind overcast, rainy, snowy, foggy or stormy skies.
    void DrawAmbientCelestial(DrawingContext ctx, double w, double h, double m, double cx, double cy, bool showMoonDisc)
    {
        switch (_scene.Phase)
        {
            case DayPhase.Dawn:
                // Low eastern morning rose-gold & apricot glow rising from the left horizon.
                Glow(ctx, w * 0.18, h * 0.72, m * 0.46, m * 0.34, Rgb(255, 194, 176), 0.62);
                Glow(ctx, w * 0.74, h * 0.26, m * 0.34, m * 0.24, Rgb(186, 206, 255), 0.32);
                break;
            case DayPhase.Day:
                Glow(ctx, cx * 1.35, cy * 1.05, m * 0.36, m * 0.28, _look.Glow, 0.58);
                Glow(ctx, w * 0.80, h * 0.28, m * 0.34, m * 0.25, Rgb(196, 232, 255), 0.34);
                break;
            case DayPhase.Evening:
                // Low western sunset ember-coral & golden-amber horizon bloom lighting the clouds from underneath.
                Glow(ctx, w * 0.80, h * 0.70, m * 0.50, m * 0.36, Rgb(255, 152, 112), 0.68);
                Glow(ctx, w * 0.28, h * 0.78, m * 0.38, m * 0.28, Rgb(244, 178, 146), 0.42);
                break;
            case DayPhase.Night:
                Glow(ctx, w * 0.82, h * 0.82, m * 0.42, m * 0.32, Rgb(146, 152, 228), 0.34);
                if (showMoonDisc)
                {
                    using (ctx.PushOpacity(0.72)) Moon(ctx, cx, cy, m);
                }
                else
                {
                    Glow(ctx, cx * 1.15, cy * 1.05, m * 0.26, m * 0.22, _look.Glow, 0.40);
                }
                break;
        }
    }

    // ---- 1. Clear: Dawn (low rose-gold sunrise), Day (high sunbeams & bokeh), Evening (crimson-amber sunset), Night (aurora & moon)

    void RenderClear(DrawingContext ctx, double w, double h, double m, double cx, double cy)
    {
        if (_scene.Phase == DayPhase.Night)
        {
            RenderClearNight(ctx, w, h, m, cx, cy);
            return;
        }

        if (_scene.Phase == DayPhase.Dawn)
        {
            var (sx, sy) = (w * 0.17, h * 0.62);
            Glow(ctx, sx, sy, m * 0.48, m * 0.36, Rgb(255, 188, 168), 0.68);
            Glow(ctx, w * 0.76, h * 0.24, m * 0.36, m * 0.26, Rgb(176, 198, 255), 0.34);
            HorizonBeams(ctx, sx, sy, m, Rgb(255, 226, 200), Rgb(255, 178, 168), [-0.95, -0.62, -0.32, -0.05]);
            Sun(ctx, sx, sy, m * 0.92, Rgb(255, 250, 236), Rgb(255, 208, 164), Rgb(246, 138, 128));
            LensBokeh(ctx, sx, sy, w * 0.72, h * 0.30);
        }
        else if (_scene.Phase == DayPhase.Evening)
        {
            var (sx, sy) = (w * 0.82, h * 0.60);
            Glow(ctx, sx, sy, m * 0.52, m * 0.38, Rgb(255, 142, 98), 0.74);
            Glow(ctx, w * 0.22, h * 0.78, m * 0.42, m * 0.30, Rgb(236, 136, 148), 0.46);
            HorizonBeams(ctx, sx, sy, m, Rgb(255, 224, 172), Rgb(255, 138, 108), [-2.98, -2.68, -2.36, -2.02]);
            Sun(ctx, sx, sy, m * 1.04, Rgb(255, 248, 220), Rgb(255, 184, 112), Rgb(238, 98, 76));
            LensBokeh(ctx, sx, sy, w * 0.24, h * 0.34);
        }
        else
        {
            Glow(ctx, w * 0.86, h * 0.88, m * 0.45, m * 0.38, Rgb(255, 196, 138), 0.55);
            Glow(ctx, w * 0.68, h * 0.22, m * 0.34, m * 0.26, Rgb(126, 224, 255), 0.30);
            Sunbeams(ctx, cx, cy, m);
            Sun(ctx, cx, cy, m, Rgb(255, 253, 240), Rgb(255, 232, 150), Rgb(255, 198, 92));
            LensBokeh(ctx, cx, cy, w * 0.66, h * 0.66);
        }

        Clouds(ctx, w, h, m, _pal.CloudFront, 0.70, 3, speedScale: 0.75);

        DrawWaveRibbon(ctx, w, h, 0.66, 0.085, 22, 1.35, 0.35, 0.0,
            _pal.RibbonA, _pal.RibbonB, 0.42, crestAlpha: 0.30);
        DrawWaveRibbon(ctx, w, h, 0.76, 0.075, 18, 1.75, -0.28, 2.1,
            _pal.RibbonB, _pal.RibbonA, 0.34, crestAlpha: 0.22);

        DrawWaveFill(ctx, w, h, 0.87, 14, 1.5, 0.30, 0.4,
            A(_pal.Wave1Top, 0.54), A(_pal.Wave1Bot, 0.84), crest: A(_pal.Crest, 0.58));
        DrawWaveFill(ctx, w, h, 0.93, 10, 2.1, -0.24, 2.6,
            A(_pal.Wave2Top, 0.64), A(_pal.Wave2Bot, 0.90), crest: A(_pal.Crest, 0.68));

        DrawMotes(ctx, w, h, 1.8);
    }

    void RenderClearNight(DrawingContext ctx, double w, double h, double m, double cx, double cy)
    {
        Glow(ctx, w * 0.84, h * 0.84, m * 0.44, m * 0.34, Rgb(210, 170, 250), 0.45);
        Glow(ctx, w * 0.25, h * 0.32, m * 0.36, m * 0.28, Rgb(90, 215, 225), 0.22);

        // Three overlapping pastel aurora wave curtains across upper/mid sky.
        DrawWaveRibbon(ctx, w, h, 0.24, 0.13, 30, 1.35, 0.34, 0.0,
            Rgb(74, 232, 214), Rgb(116, 178, 255), 0.38, crestAlpha: 0.42);
        DrawWaveRibbon(ctx, w, h, 0.35, 0.15, 36, 1.65, -0.26, 1.8,
            Rgb(126, 132, 255), Rgb(216, 146, 255), 0.36, crestAlpha: 0.38);
        DrawWaveRibbon(ctx, w, h, 0.46, 0.11, 24, 1.15, 0.22, 3.7,
            Rgb(242, 162, 234), Rgb(168, 158, 255), 0.30, crestAlpha: 0.28);

        if (_shooting.Active)
        {
            var u = _shooting.Age / _shooting.Life;
            var fade = Math.Sin(u * Math.PI);
            var head = new Point(_shooting.X * w, _shooting.Y * h);
            var tail = new Point(head.X - _shooting.Vx * w * 0.22, head.Y - _shooting.Vy * h * 0.22);
            var tailBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(head.X, head.Y, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(tail.X, tail.Y, RelativeUnit.Absolute),
                GradientStops =
                {
                    new GradientStop(A(Rgb(255, 252, 236), fade * 0.95), 0),
                    new GradientStop(A(Rgb(186, 210, 255), fade * 0.45), 0.45),
                    new GradientStop(A(Colors.White, 0), 1),
                },
            };
            ctx.DrawLine(new Pen(tailBrush, 2.2, lineCap: PenLineCap.Round), head, tail);
            Glow(ctx, head.X, head.Y, 9, 9, Rgb(255, 250, 224), fade * 0.8);
            ctx.DrawEllipse(Brushes.White, null, head, 2.2, 2.2);
        }

        Moon(ctx, cx, cy, m);

        DrawWaveFill(ctx, w, h, 0.86, 15, 1.4, 0.25, 0.5,
            A(_pal.Wave1Top, 0.44), A(_pal.Wave1Bot, 0.74), crest: A(_pal.Crest, 0.55));
        DrawWaveFill(ctx, w, h, 0.93, 10, 2.0, -0.22, 2.4,
            A(_pal.Wave2Top, 0.54), A(_pal.Wave2Bot, 0.86), crest: A(Colors.White, 0.58));
    }

    // ---- 2. Clouds: Dawn blush clouds, Day silver-lining, Evening sunset copper clouds, Night moonlit cloud sea

    void RenderClouds(DrawingContext ctx, double w, double h, double m, double cx, double cy)
    {
        DrawAmbientCelestial(ctx, w, h, m, cx, cy, showMoonDisc: true);

        Clouds(ctx, w, h, m, _pal.CloudBack, 0.64, 4, speedScale: 0.55, yOffset: 0.04);
        Clouds(ctx, w, h, m, _pal.CloudFront, 0.86, 5, speedScale: 1.0, yOffset: 0.10);

        DrawWaveRibbon(ctx, w, h, 0.63, 0.08, 18, 1.25, 0.24, 0.8,
            _pal.RibbonA, _pal.RibbonB, 0.30, crestAlpha: 0.20);

        DrawWaveFill(ctx, w, h, 0.76, 22, 1.35, 0.24, 0.0,
            A(_pal.Wave1Top, 0.52), A(_pal.Wave1Bot, 0.82), crest: A(_pal.Crest, 0.52));
        DrawWaveFill(ctx, w, h, 0.84, 18, 1.75, -0.20, 1.9,
            A(_pal.Wave2Top, 0.66), A(_pal.Wave2Bot, 0.90), crest: A(_pal.Crest, 0.68));
        DrawWaveFill(ctx, w, h, 0.91, 13, 2.2, 0.28, 3.6,
            A(_pal.Wave3Top, 0.78), A(_pal.Wave3Bot, 0.95), crest: A(_pal.Crest, 0.80));
    }

    // ---- 3. Rain: phase-tinted rain clouds, mist ribbon, rain streaks & concentric water ripples

    void RenderRain(DrawingContext ctx, double w, double h, double m, double cx, double cy)
    {
        DrawAmbientCelestial(ctx, w, h, m, cx, cy, showMoonDisc: false);
        Clouds(ctx, w, h, m, _pal.CloudBack, 0.58, 3, speedScale: 0.8, yOffset: 0.03);
        Clouds(ctx, w, h, m, _pal.CloudFront, 0.76, 5, speedScale: 1.15, yOffset: 0.07);

        DrawWaveRibbon(ctx, w, h, 0.64, 0.09, 18, 1.4, 0.36, 1.1,
            _pal.RibbonA, _pal.RibbonB, 0.34, crestAlpha: 0.22);

        foreach (var p in _particles)
        {
            var (x, y) = (p.X * w, p.Y * h);
            ctx.DrawLine(_rainPens[p.Bucket], new Point(x, y), new Point(x - p.Size * 0.13, y - p.Size));
        }

        DrawWaveFill(ctx, w, h, 0.82, 13, 1.7, 0.45, 0.2,
            A(_pal.Wave1Top, 0.46), A(_pal.Wave1Bot, 0.76), crest: A(_pal.Crest, 0.58));
        DrawWaveFill(ctx, w, h, 0.90, 9, 2.3, -0.38, 2.5,
            A(_pal.Wave2Top, 0.56), A(_pal.Wave2Bot, 0.88), crest: A(_pal.Crest, 0.68));

        DrawRipples(ctx, w, h, _pal.RippleLight, _pal.RippleDeep);
    }

    // ---- 4. Snow: dawn lilac, day polar cyan, evening alpenglow rose, night moonlit indigo snowdrifts & crystals

    void RenderSnow(DrawingContext ctx, double w, double h, double m, double cx, double cy)
    {
        DrawAmbientCelestial(ctx, w, h, m, cx, cy, showMoonDisc: true);
        Clouds(ctx, w, h, m, _pal.CloudFront, 0.70, 4, speedScale: 0.65);

        DrawWaveRibbon(ctx, w, h, 0.56, 0.08, 20, 1.25, 0.22, 0.7,
            _pal.RibbonA, _pal.RibbonB, 0.34, crestAlpha: 0.28);

        foreach (var p in _particles)
        {
            var (x, y) = (p.X * w, p.Y * h);
            if (p.Bucket == 2)
            {
                DrawSnowflake(ctx, x, y, p.Size, _t * p.Spin + p.Phase);
            }
            else if (p.Bucket == 1)
            {
                Glow(ctx, x, y, p.Size * 2.1, p.Size * 2.1, Colors.White, 0.44);
                ctx.DrawEllipse(_dotBrushes[2], null, new Point(x, y), p.Size * 0.82, p.Size * 0.82);
            }
            else
            {
                ctx.DrawEllipse(_dotBrushes[1], null, new Point(x, y), p.Size, p.Size);
            }
        }

        DrawWaveFill(ctx, w, h, 0.81, 18, 1.15, 0.12, 0.3,
            A(_pal.Wave1Top, 0.56), A(_pal.Wave1Bot, 0.86), crest: A(_pal.Crest, 0.70));
        DrawWaveFill(ctx, w, h, 0.88, 14, 1.55, -0.10, 2.2,
            A(_pal.Wave2Top, 0.72), A(_pal.Wave2Bot, 0.94), crest: A(_pal.Crest, 0.84));
        DrawWaveFill(ctx, w, h, 0.94, 9, 2.0, 0.14, 4.1,
            A(_pal.Wave3Top, 0.85), A(_pal.Wave3Bot, 0.98), crest: A(Colors.White, 0.92));
    }

    // ---- 5. Fog: veiled dawn sun / day sun / sunset orb / moon halo behind layered watercolor mist waves

    void RenderFog(DrawingContext ctx, double w, double h, double m, double cx, double cy)
    {
        var (ox, oy) = _scene.Phase switch
        {
            DayPhase.Dawn => (w * 0.20, h * 0.60),
            DayPhase.Evening => (w * 0.78, h * 0.58),
            _ => (cx * 1.25, cy * 1.15),
        };
        Glow(ctx, ox, oy, m * 0.34, m * 0.32, _look.Glow, 0.66);
        Glow(ctx, ox, oy, m * 0.11, m * 0.11, Colors.White, _scene.Phase == DayPhase.Night ? 0.42 : 0.56);

        DrawWaveRibbon(ctx, w, h, 0.24, 0.11, 20, 1.1, 0.18, 0.0,
            _pal.CloudFront, _pal.RibbonB, 0.46, crestAlpha: 0.24);
        DrawWaveRibbon(ctx, w, h, 0.42, 0.13, 24, 1.45, -0.15, 1.9,
            _pal.RibbonA, _pal.RibbonB, 0.44, crestAlpha: 0.22);
        DrawWaveRibbon(ctx, w, h, 0.59, 0.12, 18, 1.25, 0.21, 3.8,
            _pal.RibbonB, _pal.CloudBack, 0.48, crestAlpha: 0.26);

        DrawWaveFill(ctx, w, h, 0.72, 20, 1.05, -0.16, 0.9,
            A(_pal.Wave1Top, 0.48), A(_pal.Wave1Bot, 0.80), crest: A(_pal.Crest, 0.42));
        DrawWaveFill(ctx, w, h, 0.83, 15, 1.45, 0.20, 2.7,
            A(_pal.Wave2Top, 0.60), A(_pal.Wave2Bot, 0.90), crest: A(_pal.Crest, 0.52));
        DrawWaveFill(ctx, w, h, 0.91, 11, 1.85, -0.18, 4.4,
            A(_pal.Wave3Top, 0.72), A(_pal.Wave3Bot, 0.95), crest: A(_pal.Crest, 0.62));

        DrawMotes(ctx, w, h, 0.9);
    }

    // ---- 6. Storm: phase-lit thunderheads, sweeping gust ribbons, forked lightning & churned ripples

    void RenderStorm(DrawingContext ctx, double w, double h, double m, double cx, double cy)
    {
        DrawAmbientCelestial(ctx, w, h, m, cx, cy, showMoonDisc: false);

        var boltTint = _scene.Phase switch
        {
            DayPhase.Dawn => Rgb(232, 176, 255),
            DayPhase.Evening => Rgb(255, 166, 212),
            DayPhase.Night => Rgb(168, 198, 255),
            _ => Rgb(188, 156, 255),
        };
        if (_flash > 0.04)
            Glow(ctx, _boltOriginX * w, h * 0.16, m * 0.44, m * 0.30, boltTint, _flash * (_scene.Phase == DayPhase.Night ? 0.95 : 0.85));

        Clouds(ctx, w, h, m, _pal.CloudBack, 0.72, 3, speedScale: 1.35, yOffset: 0.03);
        Clouds(ctx, w, h, m, _pal.CloudFront, 0.84, 5, speedScale: 1.85, yOffset: 0.07);

        DrawWaveRibbon(ctx, w, h, 0.44, 0.08, 24, 1.8, 0.95, 0.4,
            _pal.RibbonA, _pal.RibbonB, 0.30, crestAlpha: 0.26);
        DrawWaveRibbon(ctx, w, h, 0.62, 0.07, 20, 2.2, 1.15, 2.8,
            _pal.RibbonB, _pal.RibbonA, 0.28, crestAlpha: 0.22);

        if (_flash > 0.04 && _bolt.Count > 0)
        {
            var glowColor = A(boltTint, _flash * 0.76);
            var coreColor = A(Rgb(252, 249, 255), Math.Min(1.0, _flash * 1.18));
            foreach (var seg in _bolt)
            {
                var p1 = new Point(seg.A.X * w, seg.A.Y * h);
                var p2 = new Point(seg.B.X * w, seg.B.Y * h);
                ctx.DrawLine(new Pen(new SolidColorBrush(glowColor), seg.Width * 3.8, lineCap: PenLineCap.Round), p1, p2);
                ctx.DrawLine(new Pen(new SolidColorBrush(coreColor), seg.Width, lineCap: PenLineCap.Round), p1, p2);
            }
        }

        foreach (var p in _particles)
        {
            var (x, y) = (p.X * w, p.Y * h);
            ctx.DrawLine(_rainPens[p.Bucket], new Point(x, y), new Point(x - p.Size * 0.22, y - p.Size));
        }

        DrawWaveFill(ctx, w, h, 0.82, 17, 2.0, 0.85, 0.0,
            A(_pal.Wave1Top, 0.48), A(_pal.Wave1Bot, 0.78), crest: A(_pal.Crest, 0.55));
        DrawWaveFill(ctx, w, h, 0.90, 12, 2.6, -0.72, 2.2,
            A(_pal.Wave2Top, 0.58), A(_pal.Wave2Bot, 0.88), crest: A(_pal.Crest, 0.64));
        DrawRipples(ctx, w, h, _pal.RippleLight, _pal.RippleDeep);

        if (_flash > 0.02)
        {
            var wash = _scene.Phase == DayPhase.Night ? 0.36 : 0.28;
            ctx.DrawRectangle(new SolidColorBrush(A(boltTint, _flash * wash)), null, new Rect(0, 0, w, h));
        }
    }

    // ---- Shared celestial, wave, cloud, ripple & glow primitives

    void DrawMotes(DrawingContext ctx, double w, double h, double freq)
    {
        foreach (var p in _particles)
        {
            var pulse = 0.48 + 0.52 * Math.Sin(_t * freq + p.Phase);
            using (ctx.PushOpacity(pulse))
                ctx.DrawEllipse(_dotBrushes[p.Bucket], null, new Point(p.X * w, p.Y * h), p.Size, p.Size);
        }
    }

    void Sunbeams(DrawingContext ctx, double cx, double cy, double m) =>
        HorizonBeams(ctx, cx, cy, m, Rgb(255, 250, 214), Rgb(255, 232, 168), [0.22, 0.46, 0.72, 0.98, 1.24]);

    void HorizonBeams(DrawingContext ctx, double cx, double cy, double m, Color near, Color far, ReadOnlySpan<double> angles)
    {
        var len = m * 1.02;
        ReadOnlySpan<double> widths = [0.095, 0.125, 0.11, 0.14, 0.085];
        for (var i = 0; i < angles.Length; i++)
        {
            var a = angles[i] + Math.Sin(_t * 0.22 + i * 1.4) * 0.025;
            var half = widths[i % widths.Length] * 0.5;
            var alpha = 0.13 + 0.07 * Math.Sin(_t * 0.55 + i * 1.7);
            var end = new Point(cx + Math.Cos(a) * len, cy + Math.Sin(a) * len);
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(cx, cy), true);
                g.LineTo(new Point(cx + Math.Cos(a - half) * len, cy + Math.Sin(a - half) * len));
                g.LineTo(new Point(cx + Math.Cos(a + half) * len, cy + Math.Sin(a + half) * len));
                g.EndFigure(true);
            }
            var brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(cx, cy, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(end.X, end.Y, RelativeUnit.Absolute),
                GradientStops =
                {
                    new GradientStop(A(near, alpha), 0),
                    new GradientStop(A(far, alpha * 0.45), 0.5),
                    new GradientStop(A(far, 0), 1),
                },
            };
            ctx.DrawGeometry(brush, null, geo);
        }
    }

    void Sun(DrawingContext ctx, double x, double y, double m, Color core, Color mid, Color rim)
    {
        var r = Math.Clamp(m * 0.032, 26, 50);
        var breathe = 1.0 + 0.04 * Math.Sin(_t * 0.9);
        Glow(ctx, x, y, r * 9.2 * breathe, r * 9.2 * breathe, mid, 0.72);
        Glow(ctx, x, y, r * 4.0 * breathe, r * 4.0 * breathe, core, 0.82);

        var majorPen = new Pen(new SolidColorBrush(A(mid, 0.66)), 2.5, lineCap: PenLineCap.Round);
        var minorPen = new Pen(new SolidColorBrush(A(core, 0.46)), 1.5, lineCap: PenLineCap.Round);
        using (ctx.PushTransform(Matrix.CreateRotation(_t * 0.07) * Matrix.CreateTranslation(x, y)))
        {
            for (var i = 0; i < 16; i++)
            {
                var a = i * Math.Tau / 16;
                var major = i % 2 == 0;
                var inner = r * 1.38;
                var outer = r * (major ? 2.42 + 0.12 * Math.Sin(_t * 1.4 + i) : 1.90);
                ctx.DrawLine(major ? majorPen : minorPen,
                    new Point(Math.Cos(a) * inner, Math.Sin(a) * inner),
                    new Point(Math.Cos(a) * outer, Math.Sin(a) * outer));
            }
        }
        var disc = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(core, 0),
                new GradientStop(mid, 0.60),
                new GradientStop(rim, 1),
            },
        };
        ctx.DrawEllipse(disc, null, new Point(x, y), r, r);
    }

    void LensBokeh(DrawingContext ctx, double sx, double sy, double tx, double ty)
    {
        (double frac, double radius, Color color, double alpha)[] rings =
        [
            (0.32, 22, _pal.RibbonB, 0.22),
            (0.56, 36, _pal.RibbonA, 0.18),
            (0.78, 16, _look.Glow, 0.24),
        ];
        foreach (var (frac, radius, color, alpha) in rings)
        {
            var drift = Math.Sin(_t * 0.4 + frac * 5) * 6;
            var px = sx + (tx - sx) * frac + drift;
            var py = sy + (ty - sy) * frac - drift * 0.5;
            ctx.DrawEllipse(new SolidColorBrush(A(color, alpha)), new Pen(new SolidColorBrush(A(Colors.White, alpha * 1.4)), 1.2),
                new Point(px, py), radius, radius);
        }
    }

    void Moon(DrawingContext ctx, double x, double y, double m)
    {
        var r = Math.Clamp(m * 0.028, 22, 42);
        Glow(ctx, x, y, r * 6.5, r * 6.5, _look.Glow, 0.48);
        Glow(ctx, x, y, r * 2.8, r * 2.8, Rgb(255, 250, 226), 0.55);

        var bx = 0.48 * r;
        var by = -0.26 * r;
        var r2 = 0.88 * r;
        var d = Math.Sqrt(bx * bx + by * by);
        var phi = Math.Atan2(by, bx);
        var alpha = Math.Acos((r * r + d * d - r2 * r2) / (2 * r * d));
        var p1 = new Point(x + Math.Cos(phi + alpha) * r, y + Math.Sin(phi + alpha) * r);
        var p2 = new Point(x + Math.Cos(phi - alpha) * r, y + Math.Sin(phi - alpha) * r);

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(p1, true);
            g.ArcTo(p2, new Size(r, r), 0, isLargeArc: true, SweepDirection.Clockwise);
            g.ArcTo(p1, new Size(r2, r2), 0, isLargeArc: false, SweepDirection.CounterClockwise);
            g.EndFigure(true);
        }
        ctx.DrawGeometry(MoonBrush, null, geo);
    }

    static void DrawSparkleStar(DrawingContext ctx, double x, double y, double r, double alpha)
    {
        var inner = r * 0.22;
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(x, y - r), true);
            g.LineTo(new Point(x + inner, y - inner));
            g.LineTo(new Point(x + r, y));
            g.LineTo(new Point(x + inner, y + inner));
            g.LineTo(new Point(x, y + r));
            g.LineTo(new Point(x - inner, y + inner));
            g.LineTo(new Point(x - r, y));
            g.LineTo(new Point(x - inner, y - inner));
            g.EndFigure(true);
        }
        Glow(ctx, x, y, r * 2.2, r * 2.2, Rgb(230, 236, 255), alpha * 0.35);
        ctx.DrawGeometry(new SolidColorBrush(A(Colors.White, alpha)), null, geo);
    }

    void DrawRipples(DrawingContext ctx, double w, double h, Color lightRing, Color deepRing)
    {
        foreach (var rp in _ripples)
        {
            var u = Math.Clamp(rp.Age / rp.Life, 0, 1);
            var ease = 1.0 - Math.Pow(1.0 - u, 2.2);
            var fade = Math.Pow(1.0 - u, 1.65);
            var cx = rp.X * w;
            var cy = rp.Y * h;
            var rx = 5 + rp.MaxRadius * ease;
            var ry = rx * 0.27;

            ctx.DrawEllipse(null, new Pen(new SolidColorBrush(A(deepRing, fade * 0.48)), 1.6),
                new Point(cx, cy + 1.2), rx, ry);
            ctx.DrawEllipse(null, new Pen(new SolidColorBrush(A(lightRing, fade * 0.84)), 1.2),
                new Point(cx, cy), rx, ry);

            if (u > 0.18)
            {
                var u2 = (u - 0.18) / 0.82;
                var fade2 = Math.Pow(1.0 - u2, 1.8);
                var rx2 = 4 + rp.MaxRadius * 0.66 * (1.0 - Math.Pow(1.0 - u2, 2));
                ctx.DrawEllipse(null, new Pen(new SolidColorBrush(A(lightRing, fade2 * 0.54)), 1.0),
                    new Point(cx, cy), rx2, rx2 * 0.27);
            }

            if (u < 0.16)
            {
                var sp = 1.0 - u / 0.16;
                ctx.DrawEllipse(new SolidColorBrush(A(lightRing, sp * 0.85)), null,
                    new Point(cx, cy - sp * 5.5), 1.8 * sp + 0.6, 1.8 * sp + 0.6);
            }
        }
    }

    void DrawSnowflake(DrawingContext ctx, double x, double y, double r, double angle)
    {
        using (ctx.PushTransform(Matrix.CreateRotation(angle) * Matrix.CreateTranslation(x, y)))
        {
            for (var i = 0; i < 3; i++)
            {
                var a = i * Math.PI / 3;
                var (dx, dy) = (Math.Cos(a) * r, Math.Sin(a) * r);
                ctx.DrawLine(_flakePen, new Point(-dx, -dy), new Point(dx, dy));

                var (mx, my) = (dx * 0.58, dy * 0.58);
                var b1 = a + 0.65;
                var b2 = a - 0.65;
                var bl = r * 0.34;
                ctx.DrawLine(_flakePen, new Point(mx, my), new Point(mx + Math.Cos(b1) * bl, my + Math.Sin(b1) * bl));
                ctx.DrawLine(_flakePen, new Point(mx, my), new Point(mx + Math.Cos(b2) * bl, my + Math.Sin(b2) * bl));
                ctx.DrawLine(_flakePen, new Point(-mx, -my), new Point(-mx - Math.Cos(b1) * bl, -my - Math.Sin(b1) * bl));
                ctx.DrawLine(_flakePen, new Point(-mx, -my), new Point(-mx - Math.Cos(b2) * bl, -my - Math.Sin(b2) * bl));
            }
        }
    }

    void DrawWaveRibbon(
        DrawingContext ctx, double w, double h,
        double centerFrac, double thicknessFrac, double amp, double freq, double speed, double phase,
        Color leftColor, Color rightColor, double alpha, double crestAlpha = 0)
    {
        const int steps = 56;
        var baseY = h * centerFrac;
        var halfThick = h * thicknessFrac * 0.5;
        var topPts = new Point[steps + 1];
        var botPts = new Point[steps + 1];

        for (var i = 0; i <= steps; i++)
        {
            var u = (double)i / steps;
            var x = u * w;
            var y = baseY
                + Math.Sin(u * Math.Tau * freq + _t * speed + phase) * amp
                + Math.Sin(u * Math.Tau * (freq * 0.58) - _t * speed * 0.7 + phase * 1.7) * (amp * 0.45);
            var swell = 0.65 + 0.35 * Math.Sin(u * Math.Tau * 1.15 + _t * speed * 0.45 + phase);
            topPts[i] = new Point(x, y - halfThick * swell);
            botPts[i] = new Point(x, y + halfThick * swell);
        }

        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(topPts[0], true);
            for (var i = 1; i <= steps; i++) g.LineTo(topPts[i]);
            for (var i = steps; i >= 0; i--) g.LineTo(botPts[i]);
            g.EndFigure(true);
        }

        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.2, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.8, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(A(leftColor, 0), 0),
                new GradientStop(A(leftColor, alpha), 0.25),
                new GradientStop(A(rightColor, alpha), 0.75),
                new GradientStop(A(rightColor, 0), 1),
            },
        };
        ctx.DrawGeometry(brush, null, geo);

        if (crestAlpha > 0)
        {
            var spine = new StreamGeometry();
            using (var g = spine.Open())
            {
                g.BeginFigure(new Point(0, (topPts[0].Y + botPts[0].Y) * 0.5), false);
                for (var i = 1; i <= steps; i++)
                    g.LineTo(new Point(topPts[i].X, (topPts[i].Y + botPts[i].Y) * 0.5));
                g.EndFigure(false);
            }
            var spineBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(A(Colors.White, 0), 0),
                    new GradientStop(A(Colors.White, crestAlpha), 0.35),
                    new GradientStop(A(Colors.White, crestAlpha), 0.65),
                    new GradientStop(A(Colors.White, 0), 1),
                },
            };
            ctx.DrawGeometry(null, new Pen(spineBrush, 1.5, lineCap: PenLineCap.Round), spine);
        }
    }

    void DrawWaveFill(
        DrawingContext ctx, double w, double h,
        double baseFrac, double amp, double freq, double speed, double phase,
        Color topColor, Color bottomColor, Color? crest = null)
    {
        const int steps = 56;
        var baseY = h * baseFrac;
        var pts = new Point[steps + 1];
        for (var i = 0; i <= steps; i++)
        {
            var u = (double)i / steps;
            var y = baseY
                + Math.Sin(u * Math.Tau * freq + _t * speed + phase) * amp
                + Math.Sin(u * Math.Tau * (freq * 1.65) - _t * speed * 0.6 + phase * 1.3) * (amp * 0.32);
            pts[i] = new Point(u * w, y);
        }

        var fillGeo = new StreamGeometry();
        using (var g = fillGeo.Open())
        {
            g.BeginFigure(pts[0], true);
            for (var i = 1; i <= steps; i++) g.LineTo(pts[i]);
            g.LineTo(new Point(w, h));
            g.LineTo(new Point(0, h));
            g.EndFigure(true);
        }

        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, baseY - amp, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(0, h, RelativeUnit.Absolute),
            GradientStops = { new GradientStop(topColor, 0), new GradientStop(bottomColor, 1) },
        };
        ctx.DrawGeometry(brush, null, fillGeo);

        if (crest is { } cc)
        {
            var crestGeo = new StreamGeometry();
            using (var g = crestGeo.Open())
            {
                g.BeginFigure(pts[0], false);
                for (var i = 1; i <= steps; i++) g.LineTo(pts[i]);
                g.EndFigure(false);
            }
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(cc), 1.4, lineCap: PenLineCap.Round), crestGeo);
        }
    }

    void Clouds(DrawingContext ctx, double w, double h, double m, Color c, double opacity, int count, double speedScale = 1.0, double yOffset = 0.06)
    {
        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(c, 0),
                new GradientStop(c, 0.56),
                new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1),
            },
        };
        for (var i = 0; i < count; i++)
        {
            var s = m * (0.085 + 0.032 * (i % 3));
            var x = ((i * 0.27 + _t * 0.0045 * speedScale * (1 + i % 3 * 0.45)) % 1.5 - 0.25) * w;
            var y = h * (yOffset + 0.105 * (i % 4)) + Math.Sin(_t * 0.22 + i * 1.3) * 5;
            using (ctx.PushOpacity(opacity))
                foreach (var p in Puffs)
                    ctx.DrawEllipse(brush, null, new Point(x + p.X * s, y + p.Y * s), s * p.R * 1.32, s * p.R);
        }
    }

    static void Glow(DrawingContext ctx, double x, double y, double rx, double ry, Color c, double alpha)
    {
        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(A(c, alpha), 0),
                new GradientStop(A(c, alpha * 0.35), 0.55),
                new GradientStop(A(c, 0), 1),
            },
        };
        ctx.DrawEllipse(brush, null, new Point(x, y), rx, ry);
    }

    static Color A(Color c, double alpha) =>
        Color.FromArgb((byte)(Math.Clamp(alpha, 0, 1) * 255), c.R, c.G, c.B);
}
