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
        var c = strategy == Strategy.Symbol ? Symbol(e) : Physical(e);
        return c is { } ch ? VimKey.FromChord(ch, shift, ctrl, meta) : null;
    }

    static char? Symbol(KeyEventArgs e) => e.KeySymbol is [var c] && !char.IsControl(c) ? c : null;

    // shortcut: assumes QWERTY key positions; read KeySymbol when it is ASCII if a non-QWERTY layout must work.
    static char? Physical(KeyEventArgs e) => e.PhysicalKey switch
    {
        >= PhysicalKey.A and <= PhysicalKey.Z => (char)('a' + (e.PhysicalKey - PhysicalKey.A)),
        PhysicalKey.BracketLeft => '[',
        // Platform didn't report a physical key: Key A–Z is layout-independent too (same as rss/desk HopKey).
        PhysicalKey.None when e.Key is >= Key.A and <= Key.Z => (char)('a' + (e.Key - Key.A)),
        _ => null,
    };
}
