namespace EditorCore;

/// Vim key tokens as vim writes them: "h", "G", "$", "<Esc>", "<C-r>". The host decodes platform key events into a
/// chord (unshifted base char + modifiers); this class owns what that chord means to vim.
public static class VimKey
{
    public const string Esc = "<Esc>";
    public const string Space = "<Space>"; // also the leader key
    public const string Enter = "<CR>";
    public const string Backspace = "<BS>";

    // ponytail: US QWERTY shift pairs, same assumption as the physical-key decoding in the host.
    const string Unshifted = "`1234567890-=[]\\;',./";
    const string Shifted = "~!@#$%^&*()_+{}|:\"<>?";

    /// baseChar: the unshifted key ('a'..'z', '4', '[', ...), or an already-shifted char when the host read a typed symbol.
    /// Returns null when the chord is not a vim key, so the host lets it through.
    public static string? FromChord(char baseChar, bool shift, bool ctrl, bool meta)
    {
        // Cmd (macOS) / Win chords stay OS shortcuts.
        if (meta) return null;
        if (ctrl) return baseChar is '[' or 'c' ? Esc : char.IsAsciiLetter(baseChar) ? $"<C-{char.ToLowerInvariant(baseChar)}>" : null;
        if (baseChar == ' ') return Space;
        if (!shift) return baseChar.ToString();
        if (char.IsAsciiLetterLower(baseChar)) return char.ToUpperInvariant(baseChar).ToString();
        var i = Unshifted.IndexOf(baseChar);
        return (i >= 0 ? Shifted[i] : baseChar).ToString();
    }
}
