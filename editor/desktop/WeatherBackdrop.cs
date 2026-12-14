// Animated weather scene drawn behind the translucent chrome panels (E14, E24).
// Tuned for Light theme: layered multi-stop sky gradients, flowing silk/aurora/mist/water waves,
// sunbeams, concentric raindrop ripples, crystal snowflakes, shooting stars and forked lightning.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace EditorDesktop;

public enum Scene { Clear, Night, Clouds, Rain, Snow, Fog, Storm }

/// Label, icon, 3-stop sky gradient, atmospheric glow, and the accent trio (weather badge: border, fill, text).
public sealed record SceneLook(
    string Label, string Icon,
    Color Top, Color Mid, Color Bottom,
    Color Glow,
    Color Accent, Color AccentSoft, Color AccentInk)
{
    static Color C(uint argb) => Color.FromUInt32(argb);

    public static SceneLook Of(Scene s) => s switch
    {
        Scene.Clear => new("맑음", "☀",
            C(0xFF5CB2FA), C(0xFFAEE0FF), C(0xFFFFECD2), C(0xFFFFF2B0),
            C(0xFFE8590C), C(0xFFFDECDF), C(0xFFB54208)),
        Scene.Night => new("밤", "☾",
            C(0xFF3B4894), C(0xFF7D7EC7), C(0xFFE4DAF7), C(0xFFFFF5D6),
            C(0xFF5B5BD6), C(0xFFE7E6FB), C(0xFF3E3AA8)),
        Scene.Clouds => new("흐림", "☁",
            C(0xFF7492B8), C(0xFFC1D5EC), C(0xFFEEF3F9), C(0xFFFFF6DE),
            C(0xFF4C6A92), C(0xFFE3E9F2), C(0xFF2F4A6E)),
        Scene.Rain => new("비", "☂",
            C(0xFF4F759C), C(0xFF96BCD6), C(0xFFDFEEF8), C(0xFFD6F0FF),
            C(0xFF2F78B7), C(0xFFDCEAF6), C(0xFF1F5A8C)),
        Scene.Snow => new("눈", "❄",
            C(0xFF6790C2), C(0xFFBBD7F2), C(0xFFF2F7FE), C(0xFFE8F6FF),
            C(0xFF3B82C4), C(0xFFE1EEF9), C(0xFF245F96)),
        Scene.Fog => new("안개", "≋",
            C(0xFF7A9699), C(0xFFB9CCC8), C(0xFFECF3F0), C(0xFFFFFDF2),
            C(0xFF536B6E), C(0xFFE6EEEC), C(0xFF384C4E)),
        _ => new("뇌우", "⚡",
            C(0xFF4C487D), C(0xFF8B87BC), C(0xFFDDD9EE), C(0xFFE6DDFF),
            C(0xFF6D4FD1), C(0xFFE9E3FA), C(0xFF4B33A3)),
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
    struct Particle { public double X, Y, Speed, Size, Phase, Spin; public int Bucket; }
    struct Ripple { public double X, Y, Age, Life, MaxRadius; }
    struct ShootingStar { public double X, Y, Vx, Vy, Age, Life; public bool Active; }
    readonly record struct BoltSegment(Point A, Point B, double Width);

    // Overlapping puffs forming one sculpted cloud: (dx, dy, radius) relative to cloud scale.
    static readonly (double X, double Y, double R)[] Puffs =
        [(-0.92, 0.16, 0.54), (-0.32, -0.22, 0.76), (0.38, -0.06, 0.66), (0.98, 0.2, 0.50), (0.02, 0.30, 0.72)];

    static readonly IBrush SunBrush = new RadialGradientBrush
    {
        GradientStops =
        {
            new GradientStop(Color.FromRgb(255, 253, 240), 0),
            new GradientStop(Color.FromRgb(255, 232, 150), 0.58),
            new GradientStop(Color.FromRgb(255, 198, 92), 1),
        },
    };
    static readonly IPen SunRayPen = new Pen(new SolidColorBrush(Color.FromArgb(170, 255, 218, 125)), 2.6, lineCap: PenLineCap.Round);
    static readonly IPen SunRayThinPen = new Pen(new SolidColorBrush(Color.FromArgb(115, 255, 236, 170)), 1.5, lineCap: PenLineCap.Round);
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
    Scene _scene;
    SceneLook _look = SceneLook.Of(Scene.Clear);
    Particle[] _particles = [];
    Ripple[] _ripples = [];
    ShootingStar _shooting;
    double _nextShoot = 2.6;
    List<BoltSegment> _bolt = [];
    double _boltOriginX = 0.6;
    double _nextLightning = 1.4;
    IPen[] _rainPens = [];
    IBrush[] _dotBrushes = [];
    IPen _flakePen = new Pen(Brushes.White, 1.35, lineCap: PenLineCap.Round);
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
            _timer.Interval = TimeSpan.FromMilliseconds(_scene is Scene.Rain or Scene.Storm or Scene.Snow or Scene.Night ? 33 : 40);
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
        var count = _scene switch
        {
            Scene.Rain => 185,
            Scene.Storm => 225,
            Scene.Snow => 150,
            Scene.Night => 105,
            Scene.Clear => 44,
            Scene.Fog => 34,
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
                Speed = _scene switch
                {
                    Scene.Snow => 0.025 + _rng.NextDouble() * 0.048,
                    Scene.Clear or Scene.Fog => 0.010 + _rng.NextDouble() * 0.018,
                    Scene.Storm => 1.15 + _rng.NextDouble() * 0.75,
                    _ => 0.85 + _rng.NextDouble() * 0.65,
                },
                Size = _scene switch
                {
                    Scene.Snow => bucket == 2 ? 4.2 + _rng.NextDouble() * 3.2 : 1.4 + _rng.NextDouble() * 2.6,
                    Scene.Night => i < 12 ? 2.6 + _rng.NextDouble() * 2.0 : 0.7 + _rng.NextDouble() * 1.3,
                    Scene.Clear => 1.4 + _rng.NextDouble() * 2.4,
                    Scene.Fog => 1.8 + _rng.NextDouble() * 2.8,
                    Scene.Storm => 18 + _rng.NextDouble() * 26,
                    _ => 14 + _rng.NextDouble() * 22,
                },
            };
        }

        var rippleCount = _scene switch { Scene.Rain => 18, Scene.Storm => 22, _ => 0 };
        _ripples = new Ripple[rippleCount];
        for (var i = 0; i < rippleCount; i++)
        {
            _ripples[i] = NewRipple(staggered: true);
        }

        // Depth buckets for rain streaks: far subtle slate-blue, near crisp specular blue-cyan.
        var (rr, rg, rb) = _scene == Scene.Storm ? ((byte)72, (byte)76, (byte)132) : ((byte)46, (byte)96, (byte)146);
        _rainPens =
        [
            new Pen(new SolidColorBrush(Color.FromArgb(65, rr, rg, rb)), 1.0, lineCap: PenLineCap.Round),
            new Pen(new SolidColorBrush(Color.FromArgb(115, rr, rg, rb)), 1.25, lineCap: PenLineCap.Round),
            new Pen(new SolidColorBrush(Color.FromArgb(175, (byte)Math.Min(255, rr + 30), (byte)Math.Min(255, rg + 38), (byte)Math.Min(255, rb + 42))), 1.5, lineCap: PenLineCap.Round),
        ];

        _dotBrushes = _scene switch
        {
            Scene.Clear =>
            [
                new SolidColorBrush(Color.FromArgb(95, 255, 245, 195)),
                new SolidColorBrush(Color.FromArgb(150, 255, 236, 165)),
                new SolidColorBrush(Color.FromArgb(215, 255, 252, 225)),
            ],
            Scene.Fog =>
            [
                new SolidColorBrush(Color.FromArgb(75, 255, 255, 255)),
                new SolidColorBrush(Color.FromArgb(115, 240, 250, 247)),
                new SolidColorBrush(Color.FromArgb(155, 255, 255, 255)),
            ],
            _ =>
            [
                new SolidColorBrush(Color.FromArgb(135, 255, 255, 255)),
                new SolidColorBrush(Color.FromArgb(195, 255, 255, 255)),
                new SolidColorBrush(Color.FromArgb(248, 255, 255, 255)),
            ],
        };
        _flakePen = new Pen(new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)), 1.25, lineCap: PenLineCap.Round);
    }

    Ripple NewRipple(bool staggered)
    {
        var life = _scene == Scene.Storm ? 0.9 + _rng.NextDouble() * 0.7 : 1.2 + _rng.NextDouble() * 1.1;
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
        var windSlope = _scene == Scene.Storm ? 0.22 : 0.13;
        for (var i = 0; i < _particles.Length; i++)
        {
            ref var p = ref _particles[i];
            switch (_scene)
            {
                case Scene.Rain or Scene.Storm:
                    var speed = p.Speed * dt * (0.72 + p.Bucket * 0.26);
                    p.Y += speed;
                    p.X += speed * windSlope;
                    if (p.Y > 1.05 || p.X > 1.12)
                    {
                        p.Y = -0.05;
                        p.X = _rng.NextDouble() * 1.15 - 0.15;
                    }
                    break;
                case Scene.Snow:
                    p.Y += p.Speed * dt * (0.62 + p.Bucket * 0.30);
                    p.X += Math.Sin(_t * 0.9 + p.Phase) * 0.00075 + 0.00018;
                    if (p.Y > 1.05) { p.Y = -0.05; p.X = _rng.NextDouble(); }
                    if (p.X > 1.05) p.X = -0.05;
                    break;
                case Scene.Clear:
                    p.Y -= p.Speed * dt;
                    p.X += Math.Sin(_t * 0.65 + p.Phase) * 0.00045;
                    if (p.Y < -0.05) { p.Y = 1.05; p.X = _rng.NextDouble(); }
                    break;
                case Scene.Fog:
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

        if (_scene == Scene.Night)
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

        if (_scene == Scene.Storm)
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
        var segments = 10;
        for (var i = 0; i < segments; i++)
        {
            var nx = Math.Clamp(x + (_rng.NextDouble() - 0.5) * 0.055, 0.05, 0.95);
            var ny = y + 0.048 + _rng.NextDouble() * 0.025;
            var w = 3.0 - i * 0.22;
            _bolt.Add(new BoltSegment(new Point(x, y), new Point(nx, ny), Math.Max(1.0, w)));

            // Occasional jagged side fork.
            if (i is >= 2 and <= 6 && _rng.NextDouble() < 0.55)
            {
                var dir = _rng.NextDouble() < 0.5 ? -1 : 1;
                var fx = nx;
                var fy = ny;
                for (var f = 0; f < 3; f++)
                {
                    var fnx = Math.Clamp(fx + dir * (0.018 + _rng.NextDouble() * 0.028), 0.02, 0.98);
                    var fny = fy + 0.032 + _rng.NextDouble() * 0.022;
                    _bolt.Add(new BoltSegment(new Point(fx, fy), new Point(fnx, fny), Math.Max(0.8, w * (0.6 - f * 0.14))));
                    fx = fnx;
                    fy = fny;
                }
            }
            x = nx;
            y = ny;
        }
    }

    public override void Render(DrawingContext ctx)
    {
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0) return;

        ctx.DrawRectangle(_sky, null, new Rect(0, 0, w, h));
        var m = Math.Max(w, h);
        var (cx, cy) = (Math.Min(155, w * 0.14), Math.Min(150, h * 0.21));

        switch (_scene)
        {
            case Scene.Clear: RenderClear(ctx, w, h, m, cx, cy); break;
            case Scene.Night: RenderNight(ctx, w, h, m, cx, cy); break;
            case Scene.Clouds: RenderClouds(ctx, w, h, m, cx, cy); break;
            case Scene.Rain: RenderRain(ctx, w, h, m); break;
            case Scene.Snow: RenderSnow(ctx, w, h, m); break;
            case Scene.Fog: RenderFog(ctx, w, h, m, cx, cy); break;
            case Scene.Storm: RenderStorm(ctx, w, h, m); break;
        }
    }

    // ---- 1. Clear: sunlit morning, volumetric sunbeams, bokeh, golden silk waves & floating sun-motes

    void RenderClear(DrawingContext ctx, double w, double h, double m, double cx, double cy)
    {
        // Soft ambient color blooms for a luminous light-theme watercolor feel.
        Glow(ctx, w * 0.86, h * 0.88, m * 0.45, m * 0.38, Color.FromRgb(255, 196, 138), 0.55);
        Glow(ctx, w * 0.68, h * 0.22, m * 0.34, m * 0.26, Color.FromRgb(126, 224, 255), 0.30);

        Sunbeams(ctx, cx, cy, m);
        Sun(ctx, cx, cy, m);
        LensBokeh(ctx, cx, cy, w * 0.66, h * 0.66);

        // Airy floating sunlit clouds.
        Clouds(ctx, w, h, m, Color.FromRgb(255, 253, 248), 0.72, 3, speedScale: 0.75);

        // Flowing sunlit breeze silk ribbons.
        DrawWaveRibbon(ctx, w, h, 0.66, 0.085, 22, 1.35, 0.35, 0.0,
            Color.FromRgb(255, 242, 196), Color.FromRgb(255, 212, 152), 0.42, crestAlpha: 0.32);
        DrawWaveRibbon(ctx, w, h, 0.76, 0.075, 18, 1.75, -0.28, 2.1,
            Color.FromRgb(152, 220, 255), Color.FromRgb(255, 232, 188), 0.34, crestAlpha: 0.24);

        // Gentle warm horizon light waves.
        DrawWaveFill(ctx, w, h, 0.87, 14, 1.5, 0.30, 0.4,
            A(Color.FromRgb(255, 236, 194), 0.52), A(Color.FromRgb(255, 248, 232), 0.82),
            crest: A(Colors.White, 0.58));
        DrawWaveFill(ctx, w, h, 0.93, 10, 2.1, -0.24, 2.6,
            A(Color.FromRgb(255, 245, 222), 0.62), A(Color.FromRgb(255, 252, 244), 0.90),
            crest: A(Colors.White, 0.68));

        // Floating golden sun-motes.
        foreach (var p in _particles)
        {
            var pulse = 0.55 + 0.45 * Math.Sin(_t * 1.8 + p.Phase);
            using (ctx.PushOpacity(pulse))
                ctx.DrawEllipse(_dotBrushes[p.Bucket], null, new Point(p.X * w, p.Y * h), p.Size, p.Size);
        }
    }

    void Sunbeams(DrawingContext ctx, double cx, double cy, double m)
    {
        var len = m * 1.05;
        double[] baseAngles = [0.22, 0.46, 0.72, 0.98, 1.24];
        double[] widths = [0.095, 0.125, 0.11, 0.14, 0.085];
        for (var i = 0; i < baseAngles.Length; i++)
        {
            var a = baseAngles[i] + Math.Sin(_t * 0.22 + i * 1.4) * 0.025;
            var half = widths[i] * 0.5;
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
                    new GradientStop(A(Color.FromRgb(255, 250, 214), alpha), 0),
                    new GradientStop(A(Color.FromRgb(255, 232, 168), alpha * 0.45), 0.5),
                    new GradientStop(A(Color.FromRgb(255, 232, 168), 0), 1),
                },
            };
            ctx.DrawGeometry(brush, null, geo);
        }
    }

    void Sun(DrawingContext ctx, double x, double y, double m)
    {
        var r = Math.Clamp(m * 0.032, 26, 48);
        var breathe = 1.0 + 0.04 * Math.Sin(_t * 0.9);
        Glow(ctx, x, y, r * 9.5 * breathe, r * 9.5 * breathe, Color.FromRgb(255, 232, 148), 0.78);
        Glow(ctx, x, y, r * 4.2 * breathe, r * 4.2 * breathe, Color.FromRgb(255, 250, 215), 0.85);
        using (ctx.PushTransform(Matrix.CreateRotation(_t * 0.07) * Matrix.CreateTranslation(x, y)))
        {
            for (var i = 0; i < 16; i++)
            {
                var a = i * Math.Tau / 16;
                var major = i % 2 == 0;
                var inner = r * 1.38;
                var outer = r * (major ? 2.45 + 0.12 * Math.Sin(_t * 1.4 + i) : 1.92);
                ctx.DrawLine(major ? SunRayPen : SunRayThinPen,
                    new Point(Math.Cos(a) * inner, Math.Sin(a) * inner),
                    new Point(Math.Cos(a) * outer, Math.Sin(a) * outer));
            }
        }
        ctx.DrawEllipse(SunBrush, null, new Point(x, y), r, r);
    }

    void LensBokeh(DrawingContext ctx, double sx, double sy, double tx, double ty)
    {
        (double frac, double radius, Color color, double alpha)[] rings =
        [
            (0.32, 22, Color.FromRgb(255, 245, 200), 0.22),
            (0.56, 36, Color.FromRgb(186, 235, 255), 0.18),
            (0.78, 16, Color.FromRgb(255, 215, 175), 0.24),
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

    // ---- 2. Night: dreamy pastel twilight, flowing aurora ribbons, crescent moon, 4-pt stars & shooting stars

    void RenderNight(DrawingContext ctx, double w, double h, double m, double cx, double cy)
    {
        // Subtle twilight orchid glow bottom-right.
        Glow(ctx, w * 0.84, h * 0.84, m * 0.44, m * 0.34, Color.FromRgb(210, 170, 250), 0.45);
        Glow(ctx, w * 0.25, h * 0.32, m * 0.36, m * 0.28, Color.FromRgb(90, 215, 225), 0.22);

        // Three overlapping pastel aurora wave curtains across upper/mid sky.
        DrawWaveRibbon(ctx, w, h, 0.24, 0.13, 30, 1.35, 0.34, 0.0,
            Color.FromRgb(74, 232, 214), Color.FromRgb(116, 178, 255), 0.38, crestAlpha: 0.42);
        DrawWaveRibbon(ctx, w, h, 0.35, 0.15, 36, 1.65, -0.26, 1.8,
            Color.FromRgb(126, 132, 255), Color.FromRgb(216, 146, 255), 0.36, crestAlpha: 0.38);
        DrawWaveRibbon(ctx, w, h, 0.46, 0.11, 24, 1.15, 0.22, 3.7,
            Color.FromRgb(242, 162, 234), Color.FromRgb(168, 158, 255), 0.30, crestAlpha: 0.28);

        // Twinkling starfield + 4-point sparkle stars in the upper twilight.
        for (var i = 0; i < _particles.Length; i++)
        {
            var p = _particles[i];
            var sx = p.X * w;
            var sy = p.Y * h * 0.62;
            var twinkle = 0.45 + 0.55 * Math.Sin(_t * 1.7 + p.Phase);
            if (i < 12)
            {
                DrawSparkleStar(ctx, sx, sy, p.Size * (0.85 + 0.35 * twinkle), twinkle);
            }
            else
            {
                var bucket = (int)(twinkle * 2.99);
                ctx.DrawEllipse(_dotBrushes[Math.Clamp(bucket, 0, 2)], null, new Point(sx, sy), p.Size, p.Size);
            }
        }

        // Occasional shooting star.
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
                    new GradientStop(A(Color.FromRgb(255, 252, 236), fade * 0.95), 0),
                    new GradientStop(A(Color.FromRgb(186, 210, 255), fade * 0.45), 0.45),
                    new GradientStop(A(Colors.White, 0), 1),
                },
            };
            ctx.DrawLine(new Pen(tailBrush, 2.2, lineCap: PenLineCap.Round), head, tail);
            Glow(ctx, head.X, head.Y, 9, 9, Color.FromRgb(255, 250, 224), fade * 0.8);
            ctx.DrawEllipse(Brushes.White, null, head, 2.2, 2.2);
        }

        Moon(ctx, cx, cy, m);

        // Serene moonlit horizon waves.
        DrawWaveFill(ctx, w, h, 0.86, 15, 1.4, 0.25, 0.5,
            A(Color.FromRgb(142, 136, 214), 0.42), A(Color.FromRgb(198, 186, 240), 0.72),
            crest: A(Color.FromRgb(238, 232, 255), 0.55));
        DrawWaveFill(ctx, w, h, 0.93, 10, 2.0, -0.22, 2.4,
            A(Color.FromRgb(180, 170, 232), 0.52), A(Color.FromRgb(228, 220, 248), 0.85),
            crest: A(Colors.White, 0.58));
    }

    void Moon(DrawingContext ctx, double x, double y, double m)
    {
        var r = Math.Clamp(m * 0.028, 22, 42);
        Glow(ctx, x, y, r * 6.5, r * 6.5, _look.Glow, 0.48);
        Glow(ctx, x, y, r * 2.8, r * 2.8, Color.FromRgb(255, 250, 226), 0.55);

        // Exact circle-circle intersection crescent built with StreamGeometry (no CombinedGeometry overhead).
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
        Glow(ctx, x, y, r * 2.2, r * 2.2, Color.FromRgb(230, 236, 255), alpha * 0.35);
        ctx.DrawGeometry(new SolidColorBrush(A(Colors.White, alpha)), null, geo);
    }

    // ---- 3. Clouds: silver-lining sky, parallax clouds & dreamy rolling cloud-sea waves

    void RenderClouds(DrawingContext ctx, double w, double h, double m, double cx, double cy)
    {
        // Warm diffused silver-lining light peeking behind upper clouds.
        Glow(ctx, cx * 1.4, cy * 1.05, m * 0.34, m * 0.28, Color.FromRgb(255, 244, 212), 0.72);
        Glow(ctx, w * 0.82, h * 0.34, m * 0.32, m * 0.25, Color.FromRgb(215, 232, 250), 0.45);

        // Far soft blue-tinted clouds + closer luminous white clouds.
        Clouds(ctx, w, h, m, Color.FromRgb(212, 224, 238), 0.62, 4, speedScale: 0.55, yOffset: 0.04);
        Clouds(ctx, w, h, m, Colors.White, 0.88, 5, speedScale: 1.0, yOffset: 0.10);

        // Dreamy 3-layer rolling cloud-sea waves along the bottom.
        DrawWaveFill(ctx, w, h, 0.76, 22, 1.35, 0.24, 0.0,
            A(Color.FromRgb(196, 214, 234), 0.50), A(Color.FromRgb(226, 236, 246), 0.80),
            crest: A(Colors.White, 0.55));
        DrawWaveFill(ctx, w, h, 0.84, 18, 1.75, -0.20, 1.9,
            A(Color.FromRgb(224, 235, 246), 0.64), A(Color.FromRgb(242, 247, 252), 0.90),
            crest: A(Colors.White, 0.72));
        DrawWaveFill(ctx, w, h, 0.91, 13, 2.2, 0.28, 3.6,
            A(Color.FromRgb(245, 249, 253), 0.76), A(Colors.White, 0.95),
            crest: A(Colors.White, 0.85));
    }

    // ---- 4. Rain: fresh cerulean rain, misty breeze ribbon, water plane & concentric raindrop ripples

    void RenderRain(DrawingContext ctx, double w, double h, double m)
    {
        Glow(ctx, w * 0.22, h * 0.24, m * 0.36, m * 0.26, Color.FromRgb(186, 226, 248), 0.36);
        Clouds(ctx, w, h, m, Color.FromRgb(148, 174, 198), 0.74, 6, speedScale: 1.15);

        // Soft drifting rain-mist ribbon.
        DrawWaveRibbon(ctx, w, h, 0.64, 0.09, 18, 1.4, 0.36, 1.1,
            Color.FromRgb(188, 224, 244), Color.FromRgb(222, 242, 252), 0.34, crestAlpha: 0.22);

        // Slanted rain streaks.
        foreach (var p in _particles)
        {
            var (x, y) = (p.X * w, p.Y * h);
            ctx.DrawLine(_rainPens[p.Bucket], new Point(x, y), new Point(x - p.Size * 0.13, y - p.Size));
        }

        // Translucent undulating water surface waves at bottom.
        DrawWaveFill(ctx, w, h, 0.82, 13, 1.7, 0.45, 0.2,
            A(Color.FromRgb(124, 176, 212), 0.42), A(Color.FromRgb(180, 216, 238), 0.74),
            crest: A(Color.FromRgb(236, 249, 255), 0.60));
        DrawWaveFill(ctx, w, h, 0.90, 9, 2.3, -0.38, 2.5,
            A(Color.FromRgb(164, 206, 232), 0.52), A(Color.FromRgb(218, 238, 250), 0.86),
            crest: A(Colors.White, 0.68));

        // Concentric expanding raindrop ripples on the water surface!
        DrawRipples(ctx, w, h, Color.FromRgb(255, 255, 255), Color.FromRgb(74, 132, 178));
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

            // Primary water ring (cool shadow + crisp white highlight).
            ctx.DrawEllipse(null, new Pen(new SolidColorBrush(A(deepRing, fade * 0.45)), 1.6),
                new Point(cx, cy + 1.2), rx, ry);
            ctx.DrawEllipse(null, new Pen(new SolidColorBrush(A(lightRing, fade * 0.82)), 1.2),
                new Point(cx, cy), rx, ry);

            // Secondary echo ring slightly inside.
            if (u > 0.18)
            {
                var u2 = (u - 0.18) / 0.82;
                var fade2 = Math.Pow(1.0 - u2, 1.8);
                var rx2 = 4 + rp.MaxRadius * 0.66 * (1.0 - Math.Pow(1.0 - u2, 2));
                ctx.DrawEllipse(null, new Pen(new SolidColorBrush(A(lightRing, fade2 * 0.52)), 1.0),
                    new Point(cx, cy), rx2, rx2 * 0.27);
            }

            // Tiny impact splash droplet at birth.
            if (u < 0.16)
            {
                var sp = 1.0 - u / 0.16;
                ctx.DrawEllipse(new SolidColorBrush(A(lightRing, sp * 0.85)), null,
                    new Point(cx, cy - sp * 5.5), 1.8 * sp + 0.6, 1.8 * sp + 0.6);
            }
        }
    }

    // ---- 5. Snow: winter polar shimmer, rotating 6-armed crystal flakes & rolling snowdrifts

    void RenderSnow(DrawingContext ctx, double w, double h, double m)
    {
        // Delicate polar-pastel winter glow.
        Glow(ctx, w * 0.82, h * 0.18, m * 0.36, m * 0.26, Color.FromRgb(166, 232, 255), 0.42);
        Glow(ctx, w * 0.18, h * 0.38, m * 0.34, m * 0.28, Color.FromRgb(228, 208, 255), 0.36);

        Clouds(ctx, w, h, m, Color.FromRgb(236, 244, 252), 0.68, 4, speedScale: 0.65);

        // Soft frost-shimmer ribbon.
        DrawWaveRibbon(ctx, w, h, 0.56, 0.08, 20, 1.25, 0.22, 0.7,
            Color.FromRgb(204, 238, 255), Color.FromRgb(238, 224, 255), 0.32, crestAlpha: 0.28);

        // 3-depth snow: far ice-dust, mid bokeh snowballs, near rotating 6-arm crystals.
        foreach (var p in _particles)
        {
            var (x, y) = (p.X * w, p.Y * h);
            if (p.Bucket == 2)
            {
                DrawSnowflake(ctx, x, y, p.Size, _t * p.Spin + p.Phase);
            }
            else if (p.Bucket == 1)
            {
                Glow(ctx, x, y, p.Size * 2.1, p.Size * 2.1, Colors.White, 0.42);
                ctx.DrawEllipse(_dotBrushes[2], null, new Point(x, y), p.Size * 0.82, p.Size * 0.82);
            }
            else
            {
                ctx.DrawEllipse(_dotBrushes[1], null, new Point(x, y), p.Size, p.Size);
            }
        }

        // Three layered rolling snowdrift waves.
        DrawWaveFill(ctx, w, h, 0.81, 18, 1.15, 0.12, 0.3,
            A(Color.FromRgb(188, 214, 240), 0.55), A(Color.FromRgb(228, 240, 252), 0.86),
            crest: A(Colors.White, 0.70));
        DrawWaveFill(ctx, w, h, 0.88, 14, 1.55, -0.10, 2.2,
            A(Color.FromRgb(224, 238, 252), 0.72), A(Color.FromRgb(246, 250, 255), 0.94),
            crest: A(Colors.White, 0.85));
        DrawWaveFill(ctx, w, h, 0.94, 9, 2.0, 0.14, 4.1,
            A(Color.FromRgb(246, 250, 255), 0.85), A(Colors.White, 0.98),
            crest: A(Colors.White, 0.92));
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

                // Tiny crystal side ticks near both tips.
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

    // ---- 6. Fog: serene watercolor mist waves & veiled sun orb

    void RenderFog(DrawingContext ctx, double w, double h, double m, double cx, double cy)
    {
        // Veiled milky sun orb gently diffused behind the mist.
        Glow(ctx, cx * 1.25, cy * 1.15, m * 0.32, m * 0.32, Color.FromRgb(255, 253, 240), 0.62);
        Glow(ctx, cx * 1.25, cy * 1.15, m * 0.11, m * 0.11, Color.FromRgb(255, 255, 250), 0.55);

        // Layered drifting watercolor mist ribbons.
        DrawWaveRibbon(ctx, w, h, 0.24, 0.11, 20, 1.1, 0.18, 0.0,
            Color.FromRgb(236, 246, 242), Color.FromRgb(255, 255, 255), 0.46, crestAlpha: 0.24);
        DrawWaveRibbon(ctx, w, h, 0.42, 0.13, 24, 1.45, -0.15, 1.9,
            Color.FromRgb(216, 234, 228), Color.FromRgb(248, 252, 250), 0.44, crestAlpha: 0.22);
        DrawWaveRibbon(ctx, w, h, 0.59, 0.12, 18, 1.25, 0.21, 3.8,
            Color.FromRgb(244, 250, 248), Color.FromRgb(220, 236, 232), 0.48, crestAlpha: 0.26);

        // Rising velvet mist waves at the lower horizon.
        DrawWaveFill(ctx, w, h, 0.72, 20, 1.05, -0.16, 0.9,
            A(Color.FromRgb(216, 232, 228), 0.46), A(Color.FromRgb(238, 246, 244), 0.80),
            crest: A(Colors.White, 0.42));
        DrawWaveFill(ctx, w, h, 0.83, 15, 1.45, 0.20, 2.7,
            A(Color.FromRgb(236, 244, 242), 0.58), A(Color.FromRgb(248, 252, 250), 0.90),
            crest: A(Colors.White, 0.52));
        DrawWaveFill(ctx, w, h, 0.91, 11, 1.85, -0.18, 4.4,
            A(Color.FromRgb(246, 251, 249), 0.70), A(Colors.White, 0.95),
            crest: A(Colors.White, 0.62));

        // Ultra-soft floating dew motes.
        foreach (var p in _particles)
        {
            var pulse = 0.4 + 0.6 * Math.Sin(_t * 0.9 + p.Phase);
            using (ctx.PushOpacity(pulse))
                ctx.DrawEllipse(_dotBrushes[p.Bucket], null, new Point(p.X * w, p.Y * h), p.Size, p.Size);
        }
    }

    // ---- 7. Storm: electric violet clouds, sweeping gust waves, forked lightning & churned ripples

    void RenderStorm(DrawingContext ctx, double w, double h, double m)
    {
        // Cloud-illumination glow behind storm clouds when lightning fires.
        if (_flash > 0.04)
            Glow(ctx, _boltOriginX * w, h * 0.16, m * 0.42, m * 0.28, Color.FromRgb(224, 212, 255), _flash * 0.85);

        Clouds(ctx, w, h, m, Color.FromRgb(108, 104, 152), 0.82, 6, speedScale: 1.8);

        // Sweeping wind-gust silk ribbons.
        DrawWaveRibbon(ctx, w, h, 0.44, 0.08, 24, 1.8, 0.95, 0.4,
            Color.FromRgb(186, 178, 232), Color.FromRgb(226, 222, 248), 0.30, crestAlpha: 0.26);
        DrawWaveRibbon(ctx, w, h, 0.62, 0.07, 20, 2.2, 1.15, 2.8,
            Color.FromRgb(164, 168, 222), Color.FromRgb(212, 216, 244), 0.28, crestAlpha: 0.22);

        // Forked procedural lightning bolt.
        if (_flash > 0.04 && _bolt.Count > 0)
        {
            var glowColor = A(Color.FromRgb(188, 156, 255), _flash * 0.72);
            var coreColor = A(Color.FromRgb(250, 247, 255), Math.Min(1.0, _flash * 1.15));
            foreach (var seg in _bolt)
            {
                var p1 = new Point(seg.A.X * w, seg.A.Y * h);
                var p2 = new Point(seg.B.X * w, seg.B.Y * h);
                ctx.DrawLine(new Pen(new SolidColorBrush(glowColor), seg.Width * 3.8, lineCap: PenLineCap.Round), p1, p2);
                ctx.DrawLine(new Pen(new SolidColorBrush(coreColor), seg.Width, lineCap: PenLineCap.Round), p1, p2);
            }
        }

        // Fast driving rain.
        foreach (var p in _particles)
        {
            var (x, y) = (p.X * w, p.Y * h);
            ctx.DrawLine(_rainPens[p.Bucket], new Point(x, y), new Point(x - p.Size * 0.22, y - p.Size));
        }

        // Churned stormy water waves + brisk raindrop ripples.
        DrawWaveFill(ctx, w, h, 0.82, 17, 2.0, 0.85, 0.0,
            A(Color.FromRgb(118, 114, 168), 0.44), A(Color.FromRgb(176, 172, 216), 0.76),
            crest: A(Color.FromRgb(236, 232, 255), 0.55));
        DrawWaveFill(ctx, w, h, 0.90, 12, 2.6, -0.72, 2.2,
            A(Color.FromRgb(162, 158, 208), 0.54), A(Color.FromRgb(216, 212, 238), 0.88),
            crest: A(Colors.White, 0.62));
        DrawRipples(ctx, w, h, Color.FromRgb(245, 242, 255), Color.FromRgb(102, 96, 158));

        // Subtle atmospheric flash wash across the sky.
        if (_flash > 0.02)
            ctx.DrawRectangle(new SolidColorBrush(A(Color.FromRgb(236, 230, 255), _flash * 0.28)), null, new Rect(0, 0, w, h));
    }

    // ---- Shared wave, cloud & glow primitives

    /// Smooth full-width undulating ribbon (aurora curtain, golden breeze, mist veil, wind gust).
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

    /// Filled horizon wave rising from the bottom edge (cloud sea, water plane, snowdrift, mist bank).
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

    /// Puffy clouds drifting right; each drawn in one opacity layer so overlapping puffs stay clean.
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
