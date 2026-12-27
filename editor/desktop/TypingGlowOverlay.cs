// Keystroke-reactive ambient bottom-edge glow overlay (E38).
// Draws wide, soft, flattened elliptical radial gradients blooming upward from the bottom edge
// with fast attack / slow cubic decay, zero-idle timer stop, QWERTY spatial mapping, and brightness clamping.
// Uses pure Avalonia vector gradients with alpha compositing + soft-cap attenuation (no additive whiteout
// on the default Light theme and consistent with EditorSurfaceBackdrop's pure Avalonia rendering).
using System.Diagnostics;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace EditorDesktop;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TypingGlowColorMode
{
    AnalogousDrift,
    LeftRightTemp,
    RandomPastel,
}

public sealed class TypingGlowConfig
{
    public bool Enabled { get; set; } = true;
    /// Base peak alpha per keystroke (default: 0.20).
    public double Opacity { get; set; } = 0.20;
    /// Overall multiplier for both horizontal and vertical ellipse radii.
    public double SpreadScale { get; set; } = 1.0;
    /// Horizontal radius multiplier (independent from vertical).
    public double HorizontalScale { get; set; } = 1.0;
    /// Vertical radius multiplier (independent from horizontal).
    public double VerticalScale { get; set; } = 1.0;
    /// Maximum vertical band height fraction of the window (0.25 ~ 1.00, default: 0.75).
    public double BandHeightFraction { get; set; } = 0.75;
    /// Decay duration in milliseconds (default: 650ms).
    public int DecayMs { get; set; } = 650;
    /// Attack duration in milliseconds (default: 50ms).
    public int AttackMs { get; set; } = 50;
    public TypingGlowColorMode ColorMode { get; set; } = TypingGlowColorMode.AnalogousDrift;
    public bool SemanticKeys { get; set; } = true;
    public bool UseCaretPosition { get; set; } = false;

    public static TypingGlowConfig CreateDefault() => new();
}

public sealed class TypingGlowOverlay : Control
{
    const int MaxGlows = 22;
    const double IdleCadenceResetMs = 1200;

    readonly record struct Glow(
        double XNorm,
        double RxFrac,
        double RyFrac,
        double RxMult,
        double RyMult,
        double PeakAlpha,
        double AttackMs,
        double DecayMs,
        double CreatedMs,
        Color Color);

    readonly List<Glow> _glows = new(MaxGlows);
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    readonly Random _rng = new();
    double _currentHue = 212;
    double _lastKeyMs = -10_000;
    double _emaIntervalMs = 600;
    TypingGlowConfig _config = TypingGlowConfig.CreateDefault();

    public TypingGlowOverlay()
    {
        IsHitTestVisible = false;
        _timer.Tick += (_, _) => OnTick();
        ActualThemeVariantChanged += (_, _) =>
        {
            if (_glows.Count > 0) InvalidateVisual();
        };
    }

    public TypingGlowConfig Config
    {
        get => _config;
        set
        {
            _config = value ?? TypingGlowConfig.CreateDefault();
            if (!_config.Enabled) Clear();
        }
    }

    public void Clear()
    {
        _glows.Clear();
        _timer.Stop();
        InvalidateVisual();
    }

    /// Triggers a bottom-edge ambient glow for a key event. Returns false when ignored (disabled or modifier/function key).
    public bool Trigger(KeyEventArgs e, double? caretNormX = null)
    {
        if (!_config.Enabled) return false;
        if (IsIgnoredKey(e.Key, e.PhysicalKey)) return false;

        var nowMs = NowMs();
        var baseX = _config.UseCaretPosition && caretNormX is double cx && double.IsFinite(cx)
            ? Math.Clamp(cx, 0.06, 0.94)
            : KeyboardX(e.PhysicalKey, e.Key);
        var jitter = (_rng.NextDouble() * 2.0 - 1.0) * 0.03;
        var xNorm = Math.Clamp(baseX + jitter, 0.04, 0.96);

        var cadenceBoost = UpdateCadenceBoost(nowMs);
        var dark = ActualThemeVariant == ThemeVariant.Dark;

        var rxFrac = 0.38 + _rng.NextDouble() * 0.18;
        var ryFrac = 0.36 + _rng.NextDouble() * 0.18;
        var attackMs = Math.Clamp(_config.AttackMs, 20, 200);
        var decayMs = Math.Clamp(_config.DecayMs, 200, 2500);
        var peakAlpha = Math.Clamp(_config.Opacity, 0.04, 0.50) * (1.0 + cadenceBoost);
        var ryMult = 1.0 + cadenceBoost * 0.75; // subtle up to +15% vertical lift on fast cadence
        var rxMult = 1.0;

        Color color;
        var isEnter = IsEnter(e.Key, e.PhysicalKey);
        var isBackspace = IsBackspace(e.Key, e.PhysicalKey);
        var isSpace = IsSpace(e.Key, e.PhysicalKey);

        if (_config.SemanticKeys && isEnter)
        {
            color = HslToColor(38, 0.76, dark ? 0.62 : 0.56);
            rxMult = 1.35;
        }
        else if (_config.SemanticKeys && isBackspace)
        {
            color = HslToColor(352, 0.72, dark ? 0.64 : 0.58);
            decayMs = Math.Max(220, (int)Math.Round(decayMs * 0.78));
        }
        else if (_config.SemanticKeys && isSpace)
        {
            color = HslToColor(205, 0.25, dark ? 0.78 : 0.60);
            rxMult = 1.50;
            peakAlpha *= 0.70;
        }
        else
        {
            color = PickNormalColor(xNorm, dark);
        }

        if (_glows.Count >= MaxGlows) _glows.RemoveAt(0);
        _glows.Add(new Glow(xNorm, rxFrac, ryFrac, rxMult, ryMult, peakAlpha, attackMs, decayMs, nowMs, color));

        if (!_timer.IsEnabled) _timer.Start();
        InvalidateVisual();
        return true;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    void OnTick()
    {
        var nowMs = NowMs();
        PruneExpired(nowMs);
        if (_glows.Count == 0)
        {
            _timer.Stop();
        }
        InvalidateVisual();
    }

    void PruneExpired(double nowMs)
    {
        for (var i = _glows.Count - 1; i >= 0; i--)
        {
            var g = _glows[i];
            if (nowMs - g.CreatedMs >= g.AttackMs + g.DecayMs)
                _glows.RemoveAt(i);
        }
    }

    double UpdateCadenceBoost(double nowMs)
    {
        var interval = nowMs - _lastKeyMs;
        _lastKeyMs = nowMs;
        if (interval > IdleCadenceResetMs || interval < 0)
        {
            _emaIntervalMs = 600;
            return 0;
        }
        if (interval >= 20)
            _emaIntervalMs = _emaIntervalMs * 0.72 + interval * 0.28;

        // 360ms/key -> 0.0, 85ms/key -> +0.20 (strictly capped).
        var fastness = Math.Clamp((360.0 - _emaIntervalMs) / (360.0 - 85.0), 0.0, 1.0);
        return fastness * 0.20;
    }

    Color PickNormalColor(double xNorm, bool dark) => _config.ColorMode switch
    {
        TypingGlowColorMode.LeftRightTemp => PickLeftRightTempColor(xNorm, dark),
        TypingGlowColorMode.RandomPastel => HslToColor(
            _rng.NextDouble() * 360.0,
            0.60 + _rng.NextDouble() * 0.10,
            dark ? 0.60 + _rng.NextDouble() * 0.07 : 0.56 + _rng.NextDouble() * 0.07),
        _ => PickAnalogousDriftColor(dark),
    };

    Color PickAnalogousDriftColor(bool dark)
    {
        var delta = _rng.NextDouble() * 56.0 - 28.0;
        _currentHue = (_currentHue + delta + 360.0) % 360.0;
        var s = 0.65 + _rng.NextDouble() * 0.13;
        var l = dark ? 0.58 + _rng.NextDouble() * 0.10 : 0.56 + _rng.NextDouble() * 0.08;
        return HslToColor(_currentHue, s, l);
    }

    Color PickLeftRightTempColor(double xNorm, bool dark)
    {
        var t = Math.Clamp((xNorm - 0.08) / (0.92 - 0.08), 0.0, 1.0);
        // Smooth cyan/blue (195°~220°) on the left -> warm violet/rose (275°~330°) on the right.
        var hue = 195.0 + t * 135.0 + (_rng.NextDouble() * 14.0 - 7.0);
        hue = (hue + 360.0) % 360.0;
        var s = 0.66 + _rng.NextDouble() * 0.10;
        var l = dark ? 0.60 + _rng.NextDouble() * 0.07 : 0.57 + _rng.NextDouble() * 0.06;
        return HslToColor(hue, s, l);
    }

    public override void Render(DrawingContext ctx)
    {
        if (_glows.Count == 0) return;
        var (w, h) = (Bounds.Width, Bounds.Height);
        if (w <= 0 || h <= 0) return;

        var nowMs = NowMs();
        PruneExpired(nowMs);
        if (_glows.Count == 0) return;

        var bandFraction = Math.Clamp(_config.BandHeightFraction, 0.25, 1.0);
        var canvasH = h * bandFraction;
        var spread = Math.Clamp(_config.SpreadScale, 0.5, 3.5);
        var hScale = Math.Clamp(_config.HorizontalScale, 0.5, 3.0);
        var vScale = Math.Clamp(_config.VerticalScale, 0.5, 3.0);
        var dark = ActualThemeVariant == ThemeVariant.Dark;

        // First pass: evaluate envelopes and total alpha so rapid typing never blows out.
        Span<double> alphas = stackalloc double[_glows.Count];
        Span<double> radiiScale = stackalloc double[_glows.Count];
        var totalAlpha = 0.0;
        for (var i = 0; i < _glows.Count; i++)
        {
            var g = _glows[i];
            var age = Math.Max(0, nowMs - g.CreatedMs);
            double env;
            double rScale;
            if (age < g.AttackMs)
            {
                var u = age / g.AttackMs;
                var eased = 1.0 - Math.Pow(1.0 - u, 3);
                env = eased;
                rScale = 0.78 + 0.07 * eased; // settles at 0.85x at peak
            }
            else
            {
                var u = Math.Clamp((age - g.AttackMs) / g.DecayMs, 0.0, 1.0);
                var eased = 1.0 - Math.Pow(1.0 - u, 2);
                env = Math.Pow(1.0 - u, 3); // smooth cubic decay to 0
                rScale = 0.85 + 0.30 * eased; // gently expands 0.85x -> 1.15x as it fades
            }

            var a = g.PeakAlpha * env;
            alphas[i] = a;
            radiiScale[i] = rScale;
            totalAlpha += a;
        }

        // Smooth knee compression so 1–2 strokes remain untouched while heavy mashing never turns solid.
        var softCap = Math.Max(dark ? 0.42 : 0.36, _config.Opacity * 1.8);
        var hardCap = Math.Max(dark ? 0.62 : 0.54, _config.Opacity * 2.5);
        var attenuation = 1.0;
        if (totalAlpha > softCap)
        {
            var compressed = softCap + (hardCap - softCap) * (1.0 - Math.Exp(-(totalAlpha - softCap) / (hardCap - softCap)));
            attenuation = compressed / totalAlpha;
        }

        var originY = h;
        for (var i = 0; i < _glows.Count; i++)
        {
            var alpha = alphas[i] * attenuation;
            if (alpha <= 0.002) continue;

            var g = _glows[i];
            var rScale = radiiScale[i];
            var x = g.XNorm * w;
            var rx = Math.Max(220, w * g.RxFrac * g.RxMult * spread * hScale * rScale);
            // Feather strictly inside the configured vertical band so no horizontal clipping edge can ever appear.
            var ry = Math.Min(canvasH * 0.96, Math.Max(180, h * g.RyFrac * g.RyMult * spread * vScale * rScale));

            var brush = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(A(g.Color, alpha), 0.00),
                    new GradientStop(A(g.Color, alpha * 0.45), 0.35),
                    new GradientStop(A(g.Color, alpha * 0.12), 0.70),
                    new GradientStop(A(g.Color, 0.00), 1.00),
                },
            };
            ctx.DrawEllipse(brush, null, new Point(x, originY), rx, ry);
        }
    }

    static double NowMs() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    static Color A(Color c, double alpha) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), c.R, c.G, c.B);

    static Color HslToColor(double h, double s, double l)
    {
        h = ((h % 360.0) + 360.0) % 360.0;
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);

        var c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
        var x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
        var m = l - c / 2.0;

        var (r1, g1, b1) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };

        byte Ch(double v) => (byte)Math.Clamp(Math.Round((v + m) * 255.0), 0, 255);
        return Color.FromRgb(Ch(r1), Ch(g1), Ch(b1));
    }

    static bool IsEnter(Key key, PhysicalKey phys) =>
        key is Key.Enter or Key.Return || phys is PhysicalKey.Enter or PhysicalKey.NumPadEnter;

    static bool IsBackspace(Key key, PhysicalKey phys) =>
        key == Key.Back || phys == PhysicalKey.Backspace;

    static bool IsSpace(Key key, PhysicalKey phys) =>
        key == Key.Space || phys == PhysicalKey.Space;

    static bool IsIgnoredKey(Key key, PhysicalKey phys) => key switch
    {
        Key.None or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.CapsLock
            or Key.NumLock or Key.Scroll or Key.FnUpArrow or Key.FnDownArrow
            or (>= Key.F1 and <= Key.F24) => true,
        _ => phys is PhysicalKey.ShiftLeft or PhysicalKey.ShiftRight
            or PhysicalKey.ControlLeft or PhysicalKey.ControlRight
            or PhysicalKey.AltLeft or PhysicalKey.AltRight
            or PhysicalKey.MetaLeft or PhysicalKey.MetaRight
            or PhysicalKey.CapsLock or PhysicalKey.NumLock or PhysicalKey.ScrollLock,
    };

    /// Maps physical QWERTY layout keys to normalized [0.08, 0.92] horizontal origin.
    static double KeyboardX(PhysicalKey phys, Key key)
    {
        var mapped = phys switch
        {
            // Number row
            PhysicalKey.Escape => 0.08,
            PhysicalKey.Backquote => 0.09,
            PhysicalKey.Digit1 => 0.14,
            PhysicalKey.Digit2 => 0.20,
            PhysicalKey.Digit3 => 0.26,
            PhysicalKey.Digit4 => 0.32,
            PhysicalKey.Digit5 => 0.38,
            PhysicalKey.Digit6 => 0.45,
            PhysicalKey.Digit7 => 0.51,
            PhysicalKey.Digit8 => 0.58,
            PhysicalKey.Digit9 => 0.64,
            PhysicalKey.Digit0 => 0.71,
            PhysicalKey.Minus => 0.77,
            PhysicalKey.Equal => 0.83,
            PhysicalKey.Backspace => 0.90,

            // Top letter row
            PhysicalKey.Tab => 0.11,
            PhysicalKey.Q => 0.17,
            PhysicalKey.W => 0.23,
            PhysicalKey.E => 0.30,
            PhysicalKey.R => 0.36,
            PhysicalKey.T => 0.43,
            PhysicalKey.Y => 0.50,
            PhysicalKey.U => 0.56,
            PhysicalKey.I => 0.63,
            PhysicalKey.O => 0.69,
            PhysicalKey.P => 0.76,
            PhysicalKey.BracketLeft => 0.82,
            PhysicalKey.BracketRight => 0.88,
            PhysicalKey.Backslash => 0.92,

            // Home row
            PhysicalKey.A => 0.19,
            PhysicalKey.S => 0.26,
            PhysicalKey.D => 0.33,
            PhysicalKey.F => 0.40,
            PhysicalKey.G => 0.46,
            PhysicalKey.H => 0.53,
            PhysicalKey.J => 0.60,
            PhysicalKey.K => 0.66,
            PhysicalKey.L => 0.73,
            PhysicalKey.Semicolon => 0.79,
            PhysicalKey.Quote => 0.85,
            PhysicalKey.Enter or PhysicalKey.NumPadEnter => 0.90,

            // Bottom row
            PhysicalKey.Z => 0.22,
            PhysicalKey.X => 0.29,
            PhysicalKey.C => 0.36,
            PhysicalKey.V => 0.43,
            PhysicalKey.B => 0.50,
            PhysicalKey.N => 0.57,
            PhysicalKey.M => 0.64,
            PhysicalKey.Comma => 0.71,
            PhysicalKey.Period => 0.77,
            PhysicalKey.Slash => 0.84,

            // Space & navigation
            PhysicalKey.Space => 0.50,
            PhysicalKey.ArrowLeft => 0.83,
            PhysicalKey.ArrowDown => 0.87,
            PhysicalKey.ArrowUp => 0.87,
            PhysicalKey.ArrowRight => 0.91,
            PhysicalKey.Delete or PhysicalKey.Home or PhysicalKey.End or PhysicalKey.PageUp or PhysicalKey.PageDown => 0.90,
            _ => -1.0,
        };
        if (mapped >= 0) return mapped;

        // Fallback when platform reports PhysicalKey.None.
        return key switch
        {
            >= Key.A and <= Key.Z => 0.14 + (key - Key.A) / 25.0 * 0.72,
            >= Key.D0 and <= Key.D9 => 0.14 + (key - Key.D0) / 9.0 * 0.62,
            Key.Space => 0.50,
            Key.Enter or Key.Return => 0.90,
            Key.Back => 0.90,
            Key.Tab => 0.11,
            Key.Escape => 0.08,
            Key.Left => 0.83,
            Key.Down or Key.Up => 0.87,
            Key.Right => 0.91,
            _ => 0.50,
        };
    }
}
