namespace EditorCore;

/// Vim key tokens as vim writes them: "h", "G", "<Esc>", "<C-r>". The host decodes platform key events into a
/// chord (unshifted base char + modifiers); this class owns what that chord means to vim.
public static class VimKey
{
    public const string Esc = "<Esc>";

    /// baseChar: the unshifted key ('a'..'z', '[', ...), or an already-shifted char when the host read a typed symbol.
    /// Returns null when the chord is not a vim key, so the host lets it through.
    public static string? FromChord(char baseChar, bool shift, bool ctrl, bool meta)
    {
        // Cmd (macOS) / Win chords stay OS shortcuts.
        if (meta) return null;
        if (ctrl) return baseChar == '[' ? Esc : char.IsAsciiLetter(baseChar) ? $"<C-{char.ToLowerInvariant(baseChar)}>" : null;
        return shift && char.IsAsciiLetterLower(baseChar) ? char.ToUpperInvariant(baseChar).ToString() : baseChar.ToString();
    }
}
