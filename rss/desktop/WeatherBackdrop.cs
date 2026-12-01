// Animated weather scene drawn behind the translucent panels: sky gradient, drifting glows and particles.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace RssDesktop;

public sealed class WeatherBackdrop : Control
{
    struct Particle { public double X, Y, Speed, Size, Phase; public int Bucket; }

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
            // Particles need smooth frames; glow drift alone is fine at a low rate.
            _timer.Interval = TimeSpan.FromMilliseconds(_particles.Length > 0 ? 33 : 100);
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
        var count = _scene switch { Scene.Rain => 190, Scene.Storm => 240, Scene.Snow => 140, Scene.Night => 110, _ => 0 };
        _particles = new Particle[count];
        for (var i = 0; i < count; i++)
        {
            _particles[i] = new Particle
            {
                X = _rng.NextDouble(), Y = _rng.NextDouble(), Phase = _rng.NextDouble() * Math.Tau, Bucket = _rng.Next(3),
                Speed = _scene is Scene.Snow ? 0.03 + _rng.NextDouble() * 0.05 : 0.9 + _rng.NextDouble() * 0.7,
                Size = _scene is Scene.Snow ? 1.2 + _rng.NextDouble() * 2.6 : _scene is Scene.Night ? 0.6 + _rng.NextDouble() * 1.2 : 14 + _rng.NextDouble() * 22,
            };
        }
        // Three depth buckets: far = faint, near = brighter.
        _rainPens = [.. new byte[] { 50, 85, 130 }.Select(a => (IPen)new Pen(new SolidColorBrush(Color.FromArgb(a, 205, 222, 240)), 1.1, lineCap: PenLineCap.Round))];
        _dotBrushes = [.. new byte[] { 110, 170, 235 }.Select(a => (IBrush)new SolidColorBrush(Color.FromArgb(a, 255, 255, 255)))];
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

        switch (_scene)
        {
            case Scene.Clear:
                Glow(ctx, w * 0.82 + Math.Sin(_t * 0.05) * 20, h * 0.1, m * 0.38, _look.Glow, 0.95);
                Glow(ctx, w * 0.15, h * 0.95, m * 0.35, Color.FromRgb(255, 200, 150), 0.45);
                break;
            case Scene.Night:
                Glow(ctx, w * 0.8, h * 0.14, m * 0.16, _look.Glow, 0.55);
                break;
            default:
                // Drifting cloud masses.
                var alpha = _scene switch { Scene.Fog => 0.55, Scene.Clouds or Scene.Snow => 0.5, _ => 0.22 };
                for (var i = 0; i < 5; i++)
                {
                    var x = ((i * 0.27 + _t * 0.004 * (1 + i % 2)) % 1.4 - 0.2) * w;
                    Glow(ctx, x, h * (0.12 + 0.18 * (i % 3)), m * (0.28 + 0.06 * (i % 2)), _look.Glow, alpha);
                }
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
                    var twinkle = (int)((Math.Sin(_t * 1.5 + p.Phase) + 1) * 1.49); // 0..2
                    ctx.DrawEllipse(_dotBrushes[twinkle], null, new Point(x, y * 0.7), p.Size, p.Size);
                    break;
            }
        }

        if (_flash > 0.02) ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(_flash * 110), 235, 230, 255)), null, new Rect(0, 0, w, h));
    }

    static void Glow(DrawingContext ctx, double x, double y, double r, Color c, double alpha)
    {
        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B), 0),
                new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1),
            },
        };
        ctx.DrawEllipse(brush, null, new Point(x, y), r, r);
    }
}
