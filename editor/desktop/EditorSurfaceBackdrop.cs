// Subtle animated metallic liquid-glass surface drawn behind the editor text (E29, E30).
// Uses a low-saturation, high-lightness weather-tinted sheet base for readability, paired with
// bottom-up metallic color diffusion and two sculpted animated corner waves (pure Avalonia vector drawing).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace EditorDesktop;

public sealed class EditorSurfaceBackdrop : Control
{
    readonly record struct SurfacePalette(
        Color Base,
        Color LeftCore, Color LeftMid, Color LeftRim,
        Color RightCore, Color RightMid, Color RightSoft, Color RightRim);

    static Color C(uint argb) => Color.FromUInt32(argb);

    // Light-theme palettes: high-lightness, low-saturation base tints per weather (readability first)
    // paired with soft pearlescent metallic bottom-corner tones.
    static SurfacePalette LightPalette(Scene scene) => scene switch
    {
        Scene.Clear => new(
            C(0xFFFFFDF7), // warm sunlit paper white
            C(0xFFF0C9AE), C(0xFFF8E5D6), C(0xFFC5A38F),
            C(0xFFD5CEF2), C(0xFFCBE2F7), C(0xFFD6EBF9), C(0xFF9EAEC9)),
        Scene.Night => new(
            C(0xFFF5F2FB), // pale lavender white
            C(0xFFD9CFF4), C(0xFFECE7FA), C(0xFFABA3CB),
            C(0xFFC9DFF6), C(0xFFD7D1F2), C(0xFFD9EBFA), C(0xFF9AA8CA)),
        Scene.Clouds => new(
            C(0xFFF5F7FA), // pale cool cloud gray
            C(0xFFE3DDD6), C(0xFFF2EFEA), C(0xFFB7B1AA),
            C(0xFFD0DDEF), C(0xFFE1EAF5), C(0xFFE5EEF8), C(0xFF9FAEC2)),
        Scene.Rain => new(
            C(0xFFF2F7FB), // pale misty blue
            C(0xFFC9E2EE), C(0xFFE3F0F7), C(0xFF96B4C4),
            C(0xFFC5DCF2), C(0xFFDCEAF8), C(0xFFD3ECFA), C(0xFF91AFC9)),
        Scene.Snow => new(
            C(0xFFF4F8FD), // pale frost white
            C(0xFFCEE3F8), C(0xFFE7F2FC), C(0xFF9BB4CE),
            C(0xFFDFDAF6), C(0xFFEEEBF9), C(0xFFE2F1FC), C(0xFFA4A8CB)),
        Scene.Fog => new(
            C(0xFFF4F7F6), // pale sage-mist white
            C(0xFFE4E2DA), C(0xFFF2F0EA), C(0xFFB4B2A8),
            C(0xFFCDE0DC), C(0xFFE3EFEC), C(0xFFE6F1EE), C(0xFF9BB2AD)),
        _ => new( // Storm
            C(0xFFF4F2F9), // pale slate-violet white
            C(0xFFD5CEEE), C(0xFFEAE6F7), C(0xFFA7A0C4),
            C(0xFFCAD4EE), C(0xFFE1E7F6), C(0xFFDCE2F6), C(0xFF99A3C4)),
    };

    // Dark-theme low-glare obsidian tints per weather.
    static SurfacePalette DarkPalette(Scene scene) => scene switch
    {
        Scene.Clear => new(
            C(0xFF211F1E),
            C(0xFF8C6148), C(0xFF5A4336), C(0xFFC8A088),
            C(0xFF54638A), C(0xFF424E6E), C(0xFF4A627A), C(0xFF98B0D4)),
        Scene.Night => new(
            C(0xFF1E1C26),
            C(0xFF635A94), C(0xFF423D64), C(0xFFAFA6DC),
            C(0xFF485A8C), C(0xFF3A4468), C(0xFF47577E), C(0xFF96AAE0)),
        Scene.Clouds => new(
            C(0xFF1D2024),
            C(0xFF4E687C), C(0xFF394956), C(0xFF98B4C8),
            C(0xFF546482), C(0xFF3D495E), C(0xFF485E70), C(0xFF9AB0CC)),
        Scene.Rain => new(
            C(0xFF1A2026),
            C(0xFF4E687C), C(0xFF394956), C(0xFF98B4C8),
            C(0xFF546482), C(0xFF3D495E), C(0xFF485E70), C(0xFF9AB0CC)),
        Scene.Snow => new(
            C(0xFF1C2128),
            C(0xFF4E687C), C(0xFF394956), C(0xFF98B4C8),
            C(0xFF546482), C(0xFF3D495E), C(0xFF485E70), C(0xFF9AB0CC)),
        Scene.Fog => new(
            C(0xFF1C2120),
            C(0xFF4E687C), C(0xFF394956), C(0xFF98B4C8),
            C(0xFF546482), C(0xFF3D495E), C(0xFF485E70), C(0xFF9AB0CC)),
        _ => new( // Storm
            C(0xFF1E1C25),
            C(0xFF635A94), C(0xFF423D64), C(0xFFAFA6DC),
            C(0xFF485A8C), C(0xFF3A4468), C(0xFF47577E), C(0xFF96AAE0)),
    };

    static readonly (double ScaleX, double ScaleY, double Phase, double FillAlpha, double RimAlpha, double SpecAlpha)[] Layers =
    [
        (1.00, 1.00, 0.00, 0.16, 0.17, 0.56),
        (0.74, 0.72, 0.85, 0.25, 0.23, 0.78),
    ];

    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    Scene _scene = Scene.Clear;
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

        // 1. Weather-tinted sheet base (low saturation, high lightness in Light theme for calm readability).
        ctx.DrawRectangle(new SolidColorBrush(pal.Base), null, new Rect(0, 0, w, h));

        // 2. Bottom-up metallic diffusion blooms (fading softly upward so the reading zone stays calm).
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

        // 3. Two-layer sculpted animated metallic waves nestled in the bottom-left and bottom-right corners.
        var spanX = Math.Clamp(w * 0.42, 170, 470);
        var spanY = Math.Clamp(h * 0.30, 115, 265);
        DrawCornerWaves(ctx, w, h, spanX * 0.98, spanY * 0.96, isRight: false, dark,
            pal.LeftCore, pal.LeftMid, pal.LeftRim);
        DrawCornerWaves(ctx, w, h, spanX * 1.03, spanY * 1.04, isRight: true, dark,
            pal.RightCore, pal.RightMid, pal.RightRim);
    }

    void DrawCornerWaves(
        DrawingContext ctx, double w, double h,
        double maxSpanX, double maxSpanY, bool isRight, bool dark,
        Color core, Color mid, Color rim)
    {
        const int steps = 44;
        var cornerX = isRight ? w : 0;
        var dir = isRight ? -1.0 : 1.0;
        var speed = isRight ? -0.42 : 0.38;
        var sidePhase = isRight ? 1.45 : 0.0;

        for (var l = 0; l < Layers.Length; l++)
        {
            var layer = Layers[l];
            var rx = maxSpanX * layer.ScaleX;
            var ry = maxSpanY * layer.ScaleY;
            var phase = sidePhase + layer.Phase;
            var pts = new Point[steps + 1];
            var innerPts = new Point[steps + 1];

            for (var i = 0; i <= steps; i++)
            {
                var u = (double)i / steps;
                var x = cornerX + dir * rx * u;
                // Smooth horizontal shoulder at the side edge, soft mid dip, secondary silk swell, clean landing on bottom.
                var baseElev = Math.Pow(Math.Cos(u * Math.PI * 0.5), 1.08);
                var wave = (0.10 * Math.Sin(u * Math.PI * 2.55 + phase + _t * speed)
                          + 0.045 * Math.Sin(u * Math.PI * 4.2 - _t * speed * 0.68 + phase * 1.5))
                          * (0.28 + 0.72 * Math.Sin(u * Math.PI)) * (1.0 - u);
                var elev = Math.Clamp(baseElev + wave, 0, 1.15);
                var y = h - ry * elev;
                pts[i] = new Point(x, y);
                innerPts[i] = new Point(x - dir * 2.6, Math.Min(h, y + 3.4));
            }

            // Closed sculpted wave fill.
            var fillGeo = new StreamGeometry();
            using (var g = fillGeo.Open())
            {
                g.BeginFigure(new Point(cornerX, h), true);
                g.LineTo(pts[0]);
                for (var i = 1; i <= steps; i++) g.LineTo(pts[i]);
                g.EndFigure(true);
            }

            var fillGain = dark ? 0.55 : 1.0;
            var sheenShift = 0.45 + 0.12 * Math.Sin(_t * 0.35 + phase);
            var sheenColor = dark ? Color.FromRgb(185, 198, 224) : Colors.White;
            var fillBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(pts[0].X, pts[0].Y, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(cornerX + dir * rx * 0.45, h, RelativeUnit.Absolute),
                GradientStops =
                {
                    new GradientStop(A(sheenColor, layer.FillAlpha * (dark ? 0.22 : 0.72)), 0),
                    new GradientStop(A(mid, layer.FillAlpha * 0.95 * fillGain), sheenShift),
                    new GradientStop(A(core, layer.FillAlpha * 1.25 * fillGain), 1),
                },
            };
            ctx.DrawGeometry(fillBrush, null, fillGeo);

            // Outer ridge curve (soft metallic groove + crisp hair-thin metallic bevel).
            var ridgeGeo = Polyline(pts);
            var rimAlpha = layer.RimAlpha * (dark ? 0.65 : 1.0);
            var rimBrush = FadeEnds(pts[0], pts[^1], rim, rimAlpha);
            ctx.DrawGeometry(null, new Pen(FadeEnds(pts[0], pts[^1], rim, rimAlpha * 0.32), 4.0, lineCap: PenLineCap.Round), ridgeGeo);
            ctx.DrawGeometry(null, new Pen(rimBrush, 1.05, lineCap: PenLineCap.Round), ridgeGeo);

            // Inner specular highlight ribbon (wide milky gleam + sharp white edge).
            var specGeo = Polyline(innerPts);
            var specColor = dark ? Color.FromRgb(220, 232, 255) : Colors.White;
            var specAlpha = layer.SpecAlpha * (dark ? 0.24 : 1.0);
            ctx.DrawGeometry(null, new Pen(FadeEnds(innerPts[0], innerPts[^1], specColor, specAlpha * 0.40), 6.5, lineCap: PenLineCap.Round), specGeo);
            ctx.DrawGeometry(null, new Pen(FadeEnds(innerPts[0], innerPts[^1], specColor, specAlpha), 1.45, lineCap: PenLineCap.Round), specGeo);

            // Slow traveling metallic glint along the inner ridge.
            if (l == 1)
            {
                var glintU = 0.26 + 0.38 * (0.5 + 0.5 * Math.Sin(_t * 0.30 + phase));
                var idx = Math.Clamp((int)(glintU * steps), 1, steps - 1);
                var gp = innerPts[idx];
                var angle = Math.Atan2(innerPts[idx + 1].Y - innerPts[idx - 1].Y, innerPts[idx + 1].X - innerPts[idx - 1].X);
                using (ctx.PushTransform(Matrix.CreateRotation(angle) * Matrix.CreateTranslation(gp.X, gp.Y)))
                {
                    var glintBrush = new RadialGradientBrush
                    {
                        GradientStops =
                        {
                            new GradientStop(A(specColor, dark ? 0.22 : 0.72), 0),
                            new GradientStop(A(specColor, dark ? 0.08 : 0.25), 0.5),
                            new GradientStop(A(specColor, 0), 1),
                        },
                    };
                    ctx.DrawEllipse(glintBrush, null, default, 28, 8.5);
                }
            }
        }
    }

    static StreamGeometry Polyline(Point[] pts)
    {
        var geo = new StreamGeometry();
        using var g = geo.Open();
        g.BeginFigure(pts[0], false);
        for (var i = 1; i < pts.Length; i++) g.LineTo(pts[i]);
        g.EndFigure(false);
        return geo;
    }

    static LinearGradientBrush FadeEnds(Point start, Point end, Color c, double alpha) => new()
    {
        StartPoint = new RelativePoint(start.X, start.Y, RelativeUnit.Absolute),
        EndPoint = new RelativePoint(end.X, end.Y, RelativeUnit.Absolute),
        GradientStops =
        {
            new GradientStop(A(c, alpha * 0.25), 0),
            new GradientStop(A(c, alpha), 0.22),
            new GradientStop(A(c, alpha), 0.76),
            new GradientStop(A(c, 0), 1),
        },
    };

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
