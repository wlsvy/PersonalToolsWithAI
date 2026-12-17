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
    /// Vim token for the key event, or null when it is not a vim key (the host lets it through).
    public static string? ToVim(KeyEventArgs e, Strategy strategy)
    {
        var m = e.KeyModifiers;
        bool shift = m.HasFlag(KeyModifiers.Shift), ctrl = m.HasFlag(KeyModifiers.Control), meta = m.HasFlag(KeyModifiers.Meta);
        if (e.Key == Key.Escape || e.PhysicalKey == PhysicalKey.Escape) return meta ? null : VimKey.Esc;
        if (!ctrl && !meta && e.Key == Key.Enter) return VimKey.Enter;
        if (!ctrl && !meta && e.Key == Key.Back) return VimKey.Backspace;
        var c = strategy == Strategy.Symbol ? Symbol(e) : Physical(e);
        return c is { } ch ? VimKey.FromChord(ch, shift, ctrl, meta) : null;
    }

    /// 2-set Korean layout: the jamo a QWERTY letter token ("g", "R") types, or null. Used by r in Korean input mode.
    public static string? Jamo(string key) =>
        key is [var c] && "qwertyuiopasdfghjklzxcvbnmQWERTOP".IndexOf(c) is var i and >= 0 ? "ㅂㅈㄷㄱㅅㅛㅕㅑㅐㅔㅁㄴㅇㄹㅎㅗㅓㅏㅣㅋㅌㅊㅍㅠㅜㅡㅃㅉㄸㄲㅆㅒㅖ"[i].ToString() : null;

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
        // Platform didn't report a physical key: Key A–Z is layout-independent too (same as rss/desk HopKey).
        PhysicalKey.None when e.Key is >= Key.A and <= Key.Z => (char)('a' + (e.Key - Key.A)),
        _ => null,
    };
}
