// Subtle animated metallic liquid-glass surface drawn behind the editor and TOC sheets (E29, E30).
// Combines 6 weather conditions × 4 day phases (Dawn, Day, Evening, Night) into a low-saturation,
// high-lightness sheet base for calm readability, paired with bottom-up pearlescent color diffusion.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using EditorCore;

namespace EditorDesktop;

public sealed class EditorSurfaceBackdrop : Control
{
    readonly record struct SurfacePalette(
        Color Base,
        Color LeftCore, Color LeftMid,
        Color RightCore, Color RightMid, Color RightSoft);

    static Color C(uint argb) => Color.FromUInt32(argb);

    static Color Mix(Color a, Color b, double t)
    {
        byte Ch(byte x, byte y) => (byte)Math.Clamp(Math.Round(x + (y - x) * t), 0, 255);
        return Color.FromRgb(Ch(a.R, b.R), Ch(a.G, b.G), Ch(a.B, b.B));
    }

    // Daytime Light-theme weather anchors (high-lightness, low-saturation for reading comfort).
    static SurfacePalette LightDayWeather(WeatherCondition w) => w switch
    {
        WeatherCondition.Clear => new(
            C(0xFFFFFDF7), // warm sunlit paper white
            C(0xFFF0C9AE), C(0xFFF8E5D6),
            C(0xFFD5CEF2), C(0xFFCBE2F7), C(0xFFD6EBF9)),
        WeatherCondition.Clouds => new(
            C(0xFFF5F7FA), // pale cool cloud gray
            C(0xFFE3DDD6), C(0xFFF2EFEA),
            C(0xFFD0DDEF), C(0xFFE1EAF5), C(0xFFE5EEF8)),
        WeatherCondition.Rain => new(
            C(0xFFF2F7FB), // pale misty blue
            C(0xFFC9E2EE), C(0xFFE3F0F7),
            C(0xFFC5DCF2), C(0xFFDCEAF8), C(0xFFD3ECFA)),
        WeatherCondition.Snow => new(
            C(0xFFF4F8FD), // pale frost white
            C(0xFFCEE3F8), C(0xFFE7F2FC),
            C(0xFFDFDAF6), C(0xFFEEEBF9), C(0xFFE2F1FC)),
        WeatherCondition.Fog => new(
            C(0xFFF4F7F6), // pale sage-mist white
            C(0xFFE4E2DA), C(0xFFF2F0EA),
            C(0xFFCDE0DC), C(0xFFE3EFEC), C(0xFFE6F1EE)),
        _ => new( // Storm
            C(0xFFF4F2F9), // pale slate-violet white
            C(0xFFD5CEEE), C(0xFFEAE6F7),
            C(0xFFCAD4EE), C(0xFFE1E7F6), C(0xFFDCE2F6)),
    };

    // Light-theme phase lighting overlay blended into each weather anchor.
    static SurfacePalette LightPalette(Scene scene)
    {
        var day = LightDayWeather(scene.Weather);
        return scene.Phase switch
        {
            DayPhase.Dawn => new(
                Mix(day.Base, C(0xFFFBF3F7), 0.55), // morning rosy-pearl tint
                Mix(day.LeftCore, C(0xFFF2C6D4), 0.58),
                Mix(day.LeftMid, C(0xFFF9E4EC), 0.55),
                Mix(day.RightCore, C(0xFFD2D4F4), 0.55),
                Mix(day.RightMid, C(0xFFE5E7FA), 0.52),
                Mix(day.RightSoft, C(0xFFE4DCFA), 0.50)),
            DayPhase.Evening => new(
                Mix(day.Base, C(0xFFFFF5EE), 0.62), // warm sunset apricot-rose paper tint
                Mix(day.LeftCore, C(0xFFF2BCAC), 0.65),
                Mix(day.LeftMid, C(0xFFFBE0D6), 0.60),
                Mix(day.RightCore, C(0xFFE2C6DC), 0.62),
                Mix(day.RightMid, C(0xFFF2DFE9), 0.58),
                Mix(day.RightSoft, C(0xFFF7D5C4), 0.58)),
            DayPhase.Night => new(
                Mix(day.Base, C(0xFFF3F0FB), 0.68), // calm twilight pale-lavender tint
                Mix(day.LeftCore, C(0xFFD5CCF2), 0.66),
                Mix(day.LeftMid, C(0xFFEAE5FA), 0.62),
                Mix(day.RightCore, C(0xFFC6D8F4), 0.64),
                Mix(day.RightMid, C(0xFFD9D5F2), 0.60),
                Mix(day.RightSoft, C(0xFFD4E5F8), 0.58)),
            _ => day,
        };
    }

    // Dark-theme obsidian weather anchors.
    static SurfacePalette DarkDayWeather(WeatherCondition w) => w switch
    {
        WeatherCondition.Clear => new(
            C(0xFF211F1E),
            C(0xFF8C6148), C(0xFF5A4336),
            C(0xFF54638A), C(0xFF424E6E), C(0xFF4A627A)),
        WeatherCondition.Clouds => new(
            C(0xFF1D2024),
            C(0xFF4E687C), C(0xFF394956),
            C(0xFF546482), C(0xFF3D495E), C(0xFF485E70)),
        WeatherCondition.Rain => new(
            C(0xFF1A2026),
            C(0xFF466982), C(0xFF334959),
            C(0xFF4E6387), C(0xFF384761), C(0xFF425D75)),
        WeatherCondition.Snow => new(
            C(0xFF1C2128),
            C(0xFF526E87), C(0xFF3B4E5E),
            C(0xFF5B668A), C(0xFF424B66), C(0xFF4D6278)),
        WeatherCondition.Fog => new(
            C(0xFF1C2120),
            C(0xFF4F6968), C(0xFF3A4C4B),
            C(0xFF506370), C(0xFF3B4954), C(0xFF465A61)),
        _ => new( // Storm
            C(0xFF1E1C25),
            C(0xFF635A94), C(0xFF423D64),
            C(0xFF485A8C), C(0xFF3A4468), C(0xFF47577E)),
    };

    static SurfacePalette DarkPalette(Scene scene)
    {
        var day = DarkDayWeather(scene.Weather);
        return scene.Phase switch
        {
            DayPhase.Dawn => new(
                Mix(day.Base, C(0xFF221D25), 0.55),
                Mix(day.LeftCore, C(0xFF8A5670), 0.58),
                Mix(day.LeftMid, C(0xFF593B4C), 0.55),
                Mix(day.RightCore, C(0xFF566094), 0.55),
                Mix(day.RightMid, C(0xFF3E456B), 0.52),
                Mix(day.RightSoft, C(0xFF5B5584), 0.50)),
            DayPhase.Evening => new(
                Mix(day.Base, C(0xFF241D1F), 0.60),
                Mix(day.LeftCore, C(0xFF965648), 0.62),
                Mix(day.LeftMid, C(0xFF613B34), 0.58),
                Mix(day.RightCore, C(0xFF754E74), 0.60),
                Mix(day.RightMid, C(0xFF523952), 0.56),
                Mix(day.RightSoft, C(0xFF7D534C), 0.55)),
            DayPhase.Night => new(
                Mix(day.Base, C(0xFF1A1924), 0.68),
                Mix(day.LeftCore, C(0xFF5C5490), 0.64),
                Mix(day.LeftMid, C(0xFF3D3860), 0.60),
                Mix(day.RightCore, C(0xFF43568A), 0.62),
                Mix(day.RightMid, C(0xFF334066), 0.58),
                Mix(day.RightSoft, C(0xFF42537D), 0.56)),
            _ => day,
        };
    }

    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    Scene _scene = Scene.Default;
    double _t;

    public EditorSurfaceBackdrop()
    {
        _timer.Tick += (_, _) =>
        {
            if (!IsEffectivelyVisible) return;
            _t += _timer.Interval.TotalSeconds;
            InvalidateVisual();
        };
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// Opaque left→right gradient ends for the sticky-scroll header: the weather tint, a bit darker than the sheet.
    public static (Color Left, Color Right) StickyTint(Scene scene, bool dark)
    {
        var pal = dark ? DarkPalette(scene) : LightPalette(scene);
        Color Tint(Color accent)
        {
            double mix = dark ? 0.22 : 0.30, shade = dark ? 0.85 : 0.94;
            byte Ch(byte b, byte a) => (byte)((b + (a - b) * mix) * shade);
            return Color.FromRgb(Ch(pal.Base.R, accent.R), Ch(pal.Base.G, accent.G), Ch(pal.Base.B, accent.B));
        }
        return (Tint(pal.LeftCore), Tint(pal.RightCore));
    }

    public Scene Scene
    {
        get => _scene;
        set
        {
            _scene = value;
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

    public override void Render(DrawingContext ctx)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0) return;

        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var pal = dark ? DarkPalette(_scene) : LightPalette(_scene);

        ctx.DrawRectangle(new SolidColorBrush(pal.Base), null, new Rect(0, 0, w, h));

        var breathe = 1.0 + 0.025 * Math.Sin(_t * 0.34);
        var drift = Math.Sin(_t * 0.28) * 10;
        var bloomGain = dark ? 0.52 : 1.0;

        DrawBloom(ctx, w * 0.04 + drift, h * 1.03,
            Math.Max(w * 0.48, 260) * breathe, Math.Max(h * 0.43, 210) * breathe,
            pal.LeftCore, pal.LeftMid, 0.44 * bloomGain);

        DrawBloom(ctx, w * 0.68 - drift * 0.6, h * 0.99,
            Math.Max(w * 0.36, 210) * breathe, Math.Max(h * 0.36, 180) * breathe,
            pal.RightSoft, pal.RightMid, 0.28 * bloomGain);

        DrawBloom(ctx, w * 0.96 - drift, h * 1.03,
            Math.Max(w * 0.48, 270) * breathe, Math.Max(h * 0.46, 230) * breathe,
            pal.RightCore, pal.RightMid, 0.46 * bloomGain);
    }

    static void DrawBloom(DrawingContext ctx, double x, double y, double rx, double ry, Color core, Color mid, double alpha)
    {
        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(A(core, alpha), 0),
                new GradientStop(A(mid, alpha * 0.45), 0.42),
                new GradientStop(A(mid, alpha * 0.12), 0.74),
                new GradientStop(A(mid, 0), 1),
            },
        };
        ctx.DrawEllipse(brush, null, new Point(x, y), rx, ry);
    }

    static Color A(Color c, double alpha) =>
        Color.FromArgb((byte)(Math.Clamp(alpha, 0, 1) * 255), c.R, c.G, c.B);
}
