using System.Text.RegularExpressions;

namespace EditorCore;

/// A markdown image link `![alt](url)` on a 1-based line.
public sealed record ImageLink(int Line, string Url, string Alt);

/// Finds image links in markdown text for the image panel (editor/docs/images.md). Fetching is the caller's;
/// this only reads text, so local paths or other syntaxes can be added without touching the panel.
public static partial class MarkdownImages
{
    // ![alt](url), ![alt](<url with spaces>), optional "title". Reference-style ![alt][id] is not matched.
    [GeneratedRegex("""!\[(?<alt>[^\]]*)\]\(\s*(?:<(?<angle>[^>]+)>|(?<url>[^\s)]+))(?:\s+"[^"]*")?\s*\)""")]
    private static partial Regex Link();

    [GeneratedRegex("`+[^`]*`+")]
    private static partial Regex CodeSpan();

    public static IReadOnlyList<ImageLink> Find(string text)
    {
        var links = new List<ImageLink>();
        string? fence = null; // "```" or "~~~" while inside a fenced code block
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            var trimmed = line.TrimStart();
            if (fence == null && (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)))
            {
                fence = trimmed[..3];
                continue;
            }
            if (fence != null)
            {
                if (trimmed.StartsWith(fence, StringComparison.Ordinal)) fence = null;
                continue;
            }
            foreach (Match m in Link().Matches(CodeSpan().Replace(line, "")))
            {
                var url = m.Groups["angle"].Success ? m.Groups["angle"].Value.Trim() : m.Groups["url"].Value;
                links.Add(new ImageLink(i + 1, url, m.Groups["alt"].Value));
            }
        }
        return links;
    }

    /// Index of the link closest to caretLine (1-based); on a tie the one above wins. -1 when there are none.
    public static int Nearest(IReadOnlyList<ImageLink> links, int caretLine)
    {
        var best = -1;
        for (var i = 0; i < links.Count; i++)
            if (best < 0 || Math.Abs(links[i].Line - caretLine) < Math.Abs(links[best].Line - caretLine)) best = i;
        return best;
    }

    public static bool IsWeb(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);
}
