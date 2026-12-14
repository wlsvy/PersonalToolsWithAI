// Claude panel background: an almost-white sheet that glows whitest toward the top-left, faint blue in the bottom-left and
// top-right corners, where layered silky waves curl in and slowly flow (redrawn only while visible).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RssDesktop;

public sealed class LiquidBackdrop : Control
{
    // Blue tint under each wave corner: centre as fractions of the panel, radius as a fraction of its short side,
    // drift in cycles per second, phase.
    static readonly (double X, double Y, double R, double Speed, double Phase)[] Tints =
        [(0.0, 1.0, 0.75, 0.05, 0), (1.0, 0.0, 0.75, 0.045, 1.7)];

    // Base = page colour, Glow = big soft white light, Tint = corner blue, Layers = wave sheet fills (outermost first),
    // Shade = soft fold under each wave edge, Edge = the bright line on it.
    sealed record Look(IBrush Base, IBrush Glow, IBrush Tint, IBrush[] Layers, IPen Shade, IPen Edge);

    static readonly Look LightLook = Make(Color.FromRgb(238, 244, 249), Colors.White, Color.FromRgb(206, 223, 243),
        [Color.FromArgb(0x70, 255, 255, 255), Color.FromArgb(0x50, 214, 228, 246), Color.FromArgb(0x70, 255, 255, 255), Color.FromArgb(0x50, 214, 228, 246)],
        Color.FromArgb(0x0C, 90, 120, 170), Color.FromArgb(0xF0, 255, 255, 255));
    static readonly Look DarkLook = Make(Color.FromRgb(26, 28, 36), Color.FromRgb(34, 36, 46), Color.FromRgb(30, 46, 74),
        [Color.FromArgb(0x10, 255, 255, 255), Color.FromArgb(0x10, 150, 180, 230), Color.FromArgb(0x10, 255, 255, 255), Color.FromArgb(0x10, 150, 180, 230)],
        Color.FromArgb(0x30, 0, 0, 0), Color.FromArgb(0x30, 255, 255, 255));

    static Look Make(Color bg, Color glow, Color tint, Color[] layers, Color shade, Color edge) => new(
        new SolidColorBrush(bg),
        new RadialGradientBrush
        {
            GradientStops = { new GradientStop(glow, 0), new GradientStop(glow, 0.35), new GradientStop(Color.FromArgb(0, glow.R, glow.G, glow.B), 1) },
        },
        new RadialGradientBrush { GradientStops = { new GradientStop(tint, 0), new GradientStop(Color.FromArgb(0, tint.R, tint.G, tint.B), 1) } },
        [.. layers.Select(c => (IBrush)new SolidColorBrush(c))],
        new Pen(new SolidColorBrush(shade), 10, lineCap: PenLineCap.Round),
        new Pen(new SolidColorBrush(edge), 1.4));

    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    double _t;

    public LiquidBackdrop()
    {
        IsHitTestVisible = false;
        _timer.Tick += (_, _) =>
        {
            _t += _timer.Interval.TotalSeconds;
            if (IsEffectivelyVisible) InvalidateVisual();
        };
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
        var look = ActualThemeVariant == ThemeVariant.Dark ? DarkLook : LightLook;
        ctx.FillRectangle(look.Base, new Rect(Bounds.Size));

        var n = Math.Min(w, h);
        foreach (var b in Tints)
        {
            var a = _t * b.Speed * Math.Tau + b.Phase;
            var c = new Point((b.X + 0.04 * Math.Sin(a)) * w, (b.Y + 0.03 * Math.Cos(a * 0.8)) * h);
            ctx.DrawEllipse(look.Tint, null, c, b.R * n, b.R * n);
        }
        // Whitest toward the top-left, fading out before the wave corners.
        ctx.DrawEllipse(look.Glow, null, new Point(w * 0.4, h * 0.38), w * 0.85, h * 0.85);

        Corner(ctx, look, w, h, false); // bottom-left
        Corner(ctx, look, w, h, true);  // top-right: the same sheets turned half a circle
    }

    /// Nested wave sheets in the bottom-left corner (or top-right when flipped). Each sheet runs from the left edge to the
    /// bottom edge along an S-curve: a straight chord plus a sine across it, pinned at both ends so only the middle flows.
    /// Sized by the panel's short side, so a tall panel keeps them in the corner.
    void Corner(DrawingContext ctx, Look look, double w, double h, bool flip)
    {
        Point P(double x, double y) => flip ? new(w - x, h - y) : new(x, y);
        var n = Math.Min(w, h);
        for (var k = 0; k < look.Layers.Length; k++)
        {
            var size = 1 - 0.15 * k;
            var (x0, y0) = (0.0, h - n * 0.5 * size);  // on the left edge
            var (x1, y1) = (n * 0.62 * size, h);       // on the bottom edge
            var (dx, dy) = (x1 - x0, y1 - y0);
            var len = Math.Sqrt(dx * dx + dy * dy);
            var (nx, ny) = (dy / len, -dx / len);       // chord normal, pointing away from the corner
            var phase = _t * (0.22 + 0.04 * k) + k * 0.7 + (flip ? 2.1 : 0);
            var amp = n * (0.075 - 0.008 * k);

            var sheet = new StreamGeometry();
            var edge = new StreamGeometry();
            const int steps = 64;
            using (var g = sheet.Open())
            using (var e = edge.Open())
            {
                g.BeginFigure(P(0, h), true);
                for (var s = 0; s <= steps; s++)
                {
                    var t = (double)s / steps;
                    var off = amp * Math.Sin(Math.PI * t) * Math.Sin(Math.Tau * t + phase);
                    var p = P(x0 + dx * t + nx * off, y0 + dy * t + ny * off);
                    g.LineTo(p);
                    if (s == 0) e.BeginFigure(p, false);
                    else e.LineTo(p);
                }
                g.EndFigure(true);
                e.EndFigure(false);
            }
            ctx.DrawGeometry(look.Layers[k], null, sheet);
            ctx.DrawGeometry(null, look.Shade, edge);
            ctx.DrawGeometry(null, look.Edge, edge);
        }
    }
}
