// Animated weather scene drawn behind the translucent panels: sky, sun/moon, clouds, mist and particles.
// Copied from rss/desktop/WeatherBackdrop.cs + the Scene parts of rss/desktop/Weather.cs (editor shares no code with rss).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace EditorDesktop;

public enum Scene { Clear, Night, Clouds, Rain, Snow, Fog, Storm }

/// Label, icon, sky gradient, glow color and the accent trio (weather badge: border, fill, text) of one scene.
public sealed record SceneLook(string Label, string Icon, Color Top, Color Bottom, Color Glow, Color Accent, Color AccentSoft, Color AccentInk)
{
    static Color C(uint argb) => Color.FromUInt32(argb);

    public static SceneLook Of(Scene s) => s switch
    {
        Scene.Clear => new("맑음", "☀", C(0xFF8EC5FC), C(0xFFFDE6C4), C(0xFFFFF1B8), C(0xFFE8590C), C(0xFFFDECDF), C(0xFFB54208)),
        Scene.Night => new("밤", "☾", C(0xFF27325E), C(0xFFB9AEDB), C(0xFFFFF4D6), C(0xFF5B5BD6), C(0xFFE7E6FB), C(0xFF3E3AA8)),
        Scene.Clouds => new("흐림", "☁", C(0xFF97A5B8), C(0xFFDCE1E8), C(0xFFFFFFFF), C(0xFF4C6A92), C(0xFFE3E9F2), C(0xFF2F4A6E)),
        Scene.Rain => new("비", "☂", C(0xFF6F879E), C(0xFFD3DDE7), C(0xFFFFFFFF), C(0xFF2F78B7), C(0xFFDCEAF6), C(0xFF1F5A8C)),
        Scene.Snow => new("눈", "❄", C(0xFF7F97B2), C(0xFFDDE6EF), C(0xFFFFFFFF), C(0xFF3B82C4), C(0xFFE1EEF9), C(0xFF245F96)),
        Scene.Fog => new("안개", "≋", C(0xFF8E9A9C), C(0xFFCDD3D2), C(0xFFFFFFFF), C(0xFF5F6B6D), C(0xFFE8ECEB), C(0xFF3F4A4C)),
        _ => new("뇌우", "⚡", C(0xFF625E82), C(0xFFD3CEE3), C(0xFFFFFFFF), C(0xFF6D4FD1), C(0xFFE9E3FA), C(0xFF4B33A3)),
    };

    /// WWO weather code (wttr.in) → scene.
    public static Scene Map(int code, bool day) => code switch
    {
        200 or 386 or 389 or 392 or 395 => Scene.Storm,
        179 or 182 or 185 or 227 or 230 or (>= 317 and <= 338) or 350 or (>= 362 and <= 377) => Scene.Snow,
        176 or 263 or 266 or 281 or 284 or (>= 293 and <= 314) or (>= 353 and <= 359) => Scene.Rain,
        143 or 248 or 260 => Scene.Fog,
        119 or 122 => day ? Scene.Clouds : Scene.Night,
        _ => day ? Scene.Clear : Scene.Night,
    };
}

public sealed class WeatherBackdrop : Control
{
    struct Particle { public double X, Y, Speed, Size, Phase; public int Bucket; }

    // A cloud is a few overlapping puffs: (dx, dy, radius) relative to the cloud size.
    static readonly (double X, double Y, double R)[] Puffs = [(-0.9, 0.15, 0.55), (-0.3, -0.2, 0.75), (0.4, -0.05, 0.65), (1.0, 0.2, 0.5), (0.0, 0.3, 0.7)];

    static readonly IBrush SunBrush = new RadialGradientBrush
    {
        GradientStops = { new GradientStop(Color.FromRgb(255, 251, 230), 0), new GradientStop(Color.FromRgb(255, 214, 102), 1) },
    };
    static readonly IPen RayPen = new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 214, 120)), 3, lineCap: PenLineCap.Round);
    static readonly IBrush MoonBrush = new SolidColorBrush(Color.FromRgb(255, 246, 220));

    readonly DispatcherTimer _timer = new();
    readonly Random _rng = new(7);
    Scene _scene;
    SceneLook _look = SceneLook.Of(Scene.Clear);
    Particle[] _particles = [];
    IPen[] _rainPens = [];
    IBrush[] _dotBrushes = [];
    IBrush _sky = Brushes.Transparent;
    double _t, _flash;

    public WeatherBackdrop()
    {
        _timer.Tick += (_, _) => Step(_timer.Interval.TotalSeconds);
        Scene = Scene.Clear;
    }

    public Scene Scene
    {
        get => _scene;
        set
        {
            _scene = value;
            _look = SceneLook.Of(value);
            _sky = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.3, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(_look.Top, 0), new GradientStop(_look.Bottom, 1) },
            };
            Seed();
            // Particles need smooth frames; slow drift alone is fine at a low rate.
            _timer.Interval = TimeSpan.FromMilliseconds(_particles.Length > 0 ? 33 : 66);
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

    void Seed()
    {
        var count = _scene switch { Scene.Rain => 190, Scene.Storm => 240, Scene.Snow => 160, Scene.Night => 110, _ => 0 };
        _particles = new Particle[count];
        for (var i = 0; i < count; i++)
        {
            _particles[i] = new Particle
            {
                X = _rng.NextDouble(), Y = _rng.NextDouble(), Phase = _rng.NextDouble() * Math.Tau, Bucket = _rng.Next(3),
                Speed = _scene is Scene.Snow ? 0.03 + _rng.NextDouble() * 0.05 : 0.9 + _rng.NextDouble() * 0.7,
                Size = _scene is Scene.Snow ? 1.5 + _rng.NextDouble() * 3 : _scene is Scene.Night ? 0.6 + _rng.NextDouble() * 1.2 : 14 + _rng.NextDouble() * 22,
            };
        }
        // Three depth buckets: far = faint, near = brighter.
        // Slate-blue streaks: visible on the light lower sky as well as the darker top.
        _rainPens = [.. new byte[] { 55, 95, 145 }.Select(a => (IPen)new Pen(new SolidColorBrush(Color.FromArgb(a, 52, 82, 118)), 1.1, lineCap: PenLineCap.Round))];
        _dotBrushes = [.. new byte[] { 130, 190, 245 }.Select(a => (IBrush)new SolidColorBrush(Color.FromArgb(a, 255, 255, 255)))];
    }

    void Step(double dt)
    {
        _t += dt;
        for (var i = 0; i < _particles.Length; i++)
        {
            ref var p = ref _particles[i];
            switch (_scene)
            {
                case Scene.Rain or Scene.Storm:
                    p.Y += p.Speed * dt * (0.7 + p.Bucket * 0.25);
                    p.X += p.Speed * dt * 0.12;
                    break;
                case Scene.Snow:
                    p.Y += p.Speed * dt * (0.6 + p.Bucket * 0.3);
                    p.X += Math.Sin(_t * 0.8 + p.Phase) * 0.0006;
                    break;
            }
            if (p.Y > 1.05)
            {
                p.Y = -0.05;
                p.X = _rng.NextDouble() * 1.1 - 0.1;
            }
        }
        if (_scene == Scene.Storm)
        {
            if (_rng.NextDouble() < 0.003) _flash = 1;
            _flash *= 0.88;
        }
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0) return;
        ctx.DrawRectangle(_sky, null, new Rect(0, 0, w, h));
        var m = Math.Max(w, h);
        // Sun and moon sit behind the sidebar, the most transparent panel.
        var (cx, cy) = (Math.Min(140, w * 0.15), Math.Min(170, h * 0.24));

        switch (_scene)
        {
            case Scene.Clear:
                Glow(ctx, w * 0.85, h * 0.95, m * 0.4, m * 0.4, Color.FromRgb(255, 200, 150), 0.45);
                Sun(ctx, cx, cy, m);
                Clouds(ctx, w, h, m, Colors.White, 0.6, 2);
                break;
            case Scene.Night:
                Moon(ctx, cx, cy, m);
                break;
            case Scene.Clouds:
                Clouds(ctx, w, h, m, Colors.White, 0.85, 6);
                break;
            case Scene.Rain:
                Clouds(ctx, w, h, m, Color.FromRgb(150, 166, 184), 0.75, 6);
                break;
            case Scene.Storm:
                Clouds(ctx, w, h, m, Color.FromRgb(118, 112, 150), 0.75, 6);
                break;
            case Scene.Snow:
                Clouds(ctx, w, h, m, Color.FromRgb(236, 241, 247), 0.6, 4);
                break;
            case Scene.Fog:
                Mist(ctx, w, h);
                break;
        }

        foreach (var p in _particles)
        {
            var (x, y) = (p.X * w, p.Y * h);
            switch (_scene)
            {
                case Scene.Rain or Scene.Storm:
                    ctx.DrawLine(_rainPens[p.Bucket], new Point(x, y), new Point(x - p.Size * 0.12, y - p.Size));
                    break;
                case Scene.Snow:
                    ctx.DrawEllipse(_dotBrushes[p.Bucket], null, new Point(x, y), p.Size, p.Size);
                    break;
                case Scene.Night:
                    // Stars only in the upper, darker part of the twilight sky.
                    var twinkle = (int)((Math.Sin(_t * 1.5 + p.Phase) + 1) * 1.49); // 0..2
                    ctx.DrawEllipse(_dotBrushes[twinkle], null, new Point(x, y * 0.55), p.Size, p.Size);
                    break;
            }
        }

        if (_scene == Scene.Snow) Ground(ctx, w, h, 0.16, Color.FromArgb(235, 255, 255, 255));
        if (_scene == Scene.Fog) Ground(ctx, w, h, 0.35, Color.FromArgb(200, 240, 243, 242));
        if (_flash > 0.02) ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(_flash * 110), 235, 230, 255)), null, new Rect(0, 0, w, h));
    }

    void Sun(DrawingContext ctx, double x, double y, double m)
    {
        var r = m * 0.035;
        Glow(ctx, x, y, r * 9, r * 9, _look.Glow, 0.9);
        using (ctx.PushTransform(Matrix.CreateRotation(_t * 0.08) * Matrix.CreateTranslation(x, y)))
        {
            for (var i = 0; i < 12; i++)
            {
                var a = i * Math.Tau / 12;
                var (inner, outer) = (r * 1.45, r * (i % 2 == 0 ? 2.4 : 1.95));
                ctx.DrawLine(RayPen, new Point(Math.Cos(a) * inner, Math.Sin(a) * inner), new Point(Math.Cos(a) * outer, Math.Sin(a) * outer));
            }
        }
        ctx.DrawEllipse(SunBrush, null, new Point(x, y), r, r);
    }

    void Moon(DrawingContext ctx, double x, double y, double m)
    {
        var r = m * 0.028;
        Glow(ctx, x, y, r * 6, r * 6, _look.Glow, 0.45);
        var crescent = new CombinedGeometry(GeometryCombineMode.Exclude,
            new EllipseGeometry(new Rect(x - r, y - r, r * 2, r * 2)),
            new EllipseGeometry(new Rect(x - r * 0.45, y - r * 1.2, r * 2, r * 2)));
        ctx.DrawGeometry(MoonBrush, null, crescent);
    }

    /// Puffy clouds drifting right; each is drawn in one opacity layer so overlapping puffs don't darken.
    void Clouds(DrawingContext ctx, double w, double h, double m, Color c, double opacity, int count)
    {
        var brush = new RadialGradientBrush
        {
            GradientStops = { new GradientStop(c, 0), new GradientStop(c, 0.55), new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1) },
        };
        for (var i = 0; i < count; i++)
        {
            var s = m * (0.09 + 0.035 * (i % 3));
            var x = ((i * 0.29 + _t * 0.005 * (1 + i % 3 * 0.5)) % 1.5 - 0.25) * w;
            var y = h * (0.07 + 0.12 * (i % 4));
            using (ctx.PushOpacity(opacity))
                foreach (var p in Puffs)
                    ctx.DrawEllipse(brush, null, new Point(x + p.X * s, y + p.Y * s), s * p.R * 1.3, s * p.R);
        }
    }

    /// Long soft mist bands sliding sideways at different speeds and heights.
    void Mist(DrawingContext ctx, double w, double h)
    {
        for (var i = 0; i < 8; i++)
        {
            var x = ((i * 0.37 + _t * 0.012 * (1 + i % 3 * 0.6)) % 1.6 - 0.3) * w;
            var y = h * (0.15 + 0.1 * i) + Math.Sin(_t * 0.25 + i) * 10;
            Glow(ctx, x, y, w * 0.45, h * 0.07, Colors.White, 0.5 + 0.05 * (i % 3));
        }
    }

    /// Haze or snow drift rising from the bottom edge.
    static void Ground(DrawingContext ctx, double w, double h, double height, Color c)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0), new GradientStop(c, 1) },
        };
        ctx.DrawRectangle(brush, null, new Rect(0, h * (1 - height), w, h * height));
    }

    static void Glow(DrawingContext ctx, double x, double y, double rx, double ry, Color c, double alpha)
    {
        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B), 0),
                new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1),
            },
        };
        ctx.DrawEllipse(brush, null, new Point(x, y), rx, ry);
    }
}
