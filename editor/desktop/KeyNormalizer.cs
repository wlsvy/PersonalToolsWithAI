using Avalonia.Input;
using EditorCore;

namespace EditorDesktop;

/// Where normal-mode keys are read from. The probe cycles these to compare them under the Korean IME.
enum Strategy
{
    /// e.KeySymbol, as rss/desk OnShortcut does. Layout-dependent: expected to fail with the Korean IME on.
    Symbol,
    /// e.PhysicalKey with the IME left on.
    Physical,
    /// e.PhysicalKey, and the editor's IME is turned off while in normal mode.
    PhysicalImeOff,
    /// e.PhysicalKey with the IME left on (still Korean), but compositions started in normal mode are reset and not drawn.
    PhysicalImeReset,
}

static class KeyNormalizer
{
    /// Resolves the logical Key when an active IME replaces e.Key with Key.ImeProcessed.
    public static Key ResolveKey(KeyEventArgs e) => e.Key != Key.ImeProcessed ? e.Key : e.PhysicalKey switch
    {
        >= PhysicalKey.A and <= PhysicalKey.Z => Key.A + (e.PhysicalKey - PhysicalKey.A),
        >= PhysicalKey.Digit0 and <= PhysicalKey.Digit9 => Key.D0 + (e.PhysicalKey - PhysicalKey.Digit0),
        >= PhysicalKey.F1 and <= PhysicalKey.F12 => Key.F1 + (e.PhysicalKey - PhysicalKey.F1),
        PhysicalKey.Escape => Key.Escape,
        PhysicalKey.Enter or PhysicalKey.NumPadEnter => Key.Enter,
        PhysicalKey.Backspace => Key.Back,
        PhysicalKey.Tab => Key.Tab,
        PhysicalKey.Space => Key.Space,
        PhysicalKey.CapsLock => Key.CapsLock,
        PhysicalKey.Slash => Key.OemQuestion,
        PhysicalKey.ArrowLeft => Key.Left,
        PhysicalKey.ArrowRight => Key.Right,
        PhysicalKey.ArrowUp => Key.Up,
        PhysicalKey.ArrowDown => Key.Down,
        PhysicalKey.Home => Key.Home,
        PhysicalKey.End => Key.End,
        PhysicalKey.PageUp => Key.PageUp,
        PhysicalKey.PageDown => Key.PageDown,
        _ => e.Key,
    };

    /// Vim token for the key event, or null when it is not a vim key (the host lets it through).
    public static string? ToVim(KeyEventArgs e, Strategy strategy)
    {
        var m = e.KeyModifiers;
        bool shift = m.HasFlag(KeyModifiers.Shift), ctrl = m.HasFlag(KeyModifiers.Control), meta = m.HasFlag(KeyModifiers.Meta);
        var key = ResolveKey(e);
        if (key == Key.Escape) return meta ? null : VimKey.Esc;
        if (!ctrl && !meta && key is Key.Enter or Key.Return) return VimKey.Enter;
        if (!ctrl && !meta && key == Key.Back) return VimKey.Backspace;
        var c = strategy == Strategy.Symbol ? Symbol(e) : Physical(e);
        return c is { } ch ? VimKey.FromChord(ch, shift, ctrl, meta) : null;
    }

    static char? Symbol(KeyEventArgs e) => e.KeySymbol is [var c] && !char.IsControl(c) ? c : null;

    // shortcut: assumes QWERTY key positions; read KeySymbol when it is ASCII if a non-QWERTY layout must work.
    static char? Physical(KeyEventArgs e) => e.PhysicalKey switch
    {
        >= PhysicalKey.A and <= PhysicalKey.Z => (char)('a' + (e.PhysicalKey - PhysicalKey.A)),
        PhysicalKey.Digit0 => '0', PhysicalKey.Digit1 => '1', PhysicalKey.Digit2 => '2', PhysicalKey.Digit3 => '3', PhysicalKey.Digit4 => '4',
        PhysicalKey.Digit5 => '5', PhysicalKey.Digit6 => '6', PhysicalKey.Digit7 => '7', PhysicalKey.Digit8 => '8', PhysicalKey.Digit9 => '9',
        PhysicalKey.Backquote => '`', PhysicalKey.Minus => '-', PhysicalKey.Equal => '=',
        PhysicalKey.BracketLeft => '[', PhysicalKey.BracketRight => ']', PhysicalKey.Backslash => '\\',
        PhysicalKey.Semicolon => ';', PhysicalKey.Quote => '\'',
        PhysicalKey.Comma => ',', PhysicalKey.Period => '.', PhysicalKey.Slash => '/', PhysicalKey.Space => ' ',
        // Platform didn't report a physical key: Key A–Z / D0–D9 / Space are layout-independent too (same as rss/desk HopKey).
        PhysicalKey.None when e.Key is >= Key.A and <= Key.Z => (char)('a' + (e.Key - Key.A)),
        PhysicalKey.None when e.Key is >= Key.D0 and <= Key.D9 => (char)('0' + (e.Key - Key.D0)),
        PhysicalKey.None when e.Key == Key.Space => ' ',
        _ => null,
    };
}
