namespace EditorCore;

/// Session names become file names (sessions/<name>.json), so they must be valid on both macOS and Windows.
public static class SessionName
{
    public const int MaxLength = 100;
    // Windows' invalid set is the larger one; checking it everywhere keeps a name valid on both OS.
    static readonly char[] Invalid = ['/', '\\', ':', '*', '?', '"', '<', '>', '|'];

    public static bool IsValid(string name) =>
        name.Length is > 0 and <= MaxLength
        && name == name.Trim()
        && name is not ("." or "..")
        && name.IndexOfAny(Invalid) < 0
        && !name.Any(char.IsControl);
}
