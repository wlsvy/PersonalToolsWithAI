using System.Text.RegularExpressions;

namespace RssDesktop;

/// Keyword groups from rss/keywords.md: "## group" headings, each followed by "- keyword" lines.
/// An entry belongs to every group with a keyword in its title (case-insensitive substring).
public static class Keywords
{
    public sealed record Group(string Name, List<string> Words);

    static readonly string? FilePath = Find();
    static DateTime _stamp;
    static List<Group> _groups = [];

    /// Bumps whenever the file is (re)read, so callers know to rescan.
    public static int Version { get; private set; }

    public static List<Group> Groups
    {
        get
        {
            var stamp = FilePath != null && File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : default;
            if (stamp != _stamp)
            {
                _stamp = stamp;
                _groups = stamp == default ? [] : Parse(File.ReadAllLines(FilePath!));
                Version++;
            }
            return _groups;
        }
    }

    public static IEnumerable<string> Match(string title) =>
        Groups.Where(g => g.Words.Any(w => Contains(title, w))).Select(g => g.Name);

    /// Korean keywords match anywhere ("반도체주"); ASCII ones only as whole words, so "AI" skips "said".
    /// "/pattern/" is a case-insensitive regex.
    public static bool Contains(string title, string word)
    {
        if (IsRegex(word)) return Regex.IsMatch(title, word[1..^1], RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!word.All(char.IsAscii)) return title.Contains(word, StringComparison.OrdinalIgnoreCase);
        for (var i = title.IndexOf(word, StringComparison.OrdinalIgnoreCase); i >= 0; i = title.IndexOf(word, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = i + word.Length;
            if ((i == 0 || !IsWordChar(title[i - 1])) && (end == title.Length || !IsWordChar(title[end]))) return true;
        }
        return false;
    }

    static bool IsRegex(string w) => w.Length > 2 && w[0] == '/' && w[^1] == '/';

    static bool ValidRegex(string w)
    {
        try { _ = new Regex(w[1..^1]); return true; }
        catch (ArgumentException) { return false; }
    }

    // ASCII letters/digits only: "AI반도체" still matches "AI".
    static bool IsWordChar(char c) => char.IsAsciiLetterOrDigit(c);

    public static List<Group> Parse(IEnumerable<string> lines)
    {
        var groups = new List<Group>();
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.StartsWith("## ")) groups.Add(new(line[3..].Trim(), []));
            else if (groups.Count > 0 && (line.StartsWith("- ") || line.StartsWith("* ")) && line[2..].Trim() is { Length: > 0 } w)
                if (w.Trim('`') is var k && (!IsRegex(k) || ValidRegex(k))) groups[^1].Words.Add(k); // a broken regex is skipped
        }
        return [.. groups.Where(g => g.Name != "" && g.Words.Count > 0)];
    }

    /// keywords.md in the nearest folder up from the app (rss/ when run from the repo's bin), else next to the settings file.
    static string? Find()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "keywords.md");
            if (File.Exists(p)) return p;
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "rss-desktop", "keywords.md");
    }
}
