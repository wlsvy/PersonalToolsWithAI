using System.Text.RegularExpressions;

namespace EditorCore;

/// LinkHidden = the "[" and "](url)" parts of a link, concealed away from the caret line; LinkText = the title.
public enum MdStyle { HeadingMarker, Heading, Bold, Italic, BoldItalic, Marker, InlineCode, CodeFence, CodeBlock, ListMarker, LinkText, LinkHidden }

/// A styled range inside one line; Start is relative to the line. Level = heading level (1–6) or list depth (0-based).
public readonly record struct MdSpan(int Start, int Length, MdStyle Style, int Level = 0);

/// One line's styles, whether it belongs to a fenced code block, and where its indent guides go (char indexes).
public sealed record MdLine(IReadOnlyList<MdSpan> Spans, bool InCode, int[] Guides);

/// Line-based markdown styling for the editor (editor/docs/rendering.md, test version): headings, bold / italic,
/// inline code, fenced code blocks (no per-language highlighting), list markers and indent guides. Only reads text;
/// the desktop side decides how each style looks.
public static partial class MarkdownSyntax
{
    [GeneratedRegex(@"^(#{1,6})([ \t]+|$)")]
    private static partial Regex HeadingRe();

    [GeneratedRegex(@"^[ \t]*([-*+]|\d{1,9}[.)])(?=[ \t])")]
    private static partial Regex ListRe();

    // [title](url) or [title](url "tooltip"), not an image (![..]). The title may not hold "]".
    [GeneratedRegex("""(?<!!)\[(?<text>[^\]]+)\]\((?:<[^>]+>|[^\s)]+)(?:\s+"[^"]*")?\)""")]
    private static partial Regex LinkRe();

    [GeneratedRegex("`+")]
    private static partial Regex Backticks();

    // Delimiter, then non-space ... non-space, then the same delimiter. "_" must not touch a word char (snake_case).
    [GeneratedRegex(@"(?<!\*)\*\*\*(?=\S)(.+?)(?<=\S)\*\*\*(?!\*)|(?<![\w_])___(?=\S)(.+?)(?<=\S)___(?![\w_])")]
    private static partial Regex BoldItalicRe();

    [GeneratedRegex(@"(?<!\*)\*\*(?=\S)(.+?)(?<=\S)\*\*(?!\*)|(?<![\w_])__(?=\S)(.+?)(?<=\S)__(?![\w_])")]
    private static partial Regex BoldRe();

    [GeneratedRegex(@"(?<!\*)\*(?=[^\s*])(.+?)(?<=[^\s*])\*(?!\*)|(?<![\w_])_(?=[^\s_])(.+?)(?<=[^\s_])_(?![\w_])")]
    private static partial Regex ItalicRe();

    public static IReadOnlyList<MdLine> Parse(string text)
    {
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++) lines[i] = lines[i].TrimEnd('\r');
        var unit = IndentUnit(lines);
        var result = new MdLine[lines.Length];
        string? fence = null;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var trimmed = line.TrimStart();
            var isFence = trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal);
            if (fence != null || isFence)
            {
                var opens = fence == null;
                if (opens) fence = trimmed[..3];
                else if (isFence && trimmed.StartsWith(fence!, StringComparison.Ordinal)) fence = null;
                var style = isFence && (opens || fence == null) ? MdStyle.CodeFence : MdStyle.CodeBlock;
                result[i] = new MdLine(line.Length > 0 ? [new MdSpan(0, line.Length, style)] : [], true, []);
                continue;
            }
            var spans = new List<MdSpan>();
            var guides = Guides(line, unit);
            var inlineFrom = 0;
            if (HeadingRe().Match(line) is { Success: true } h)
            {
                var level = h.Groups[1].Length;
                spans.Add(new MdSpan(0, h.Length, MdStyle.HeadingMarker, level));
                if (line.Length > h.Length) spans.Add(new MdSpan(h.Length, line.Length - h.Length, MdStyle.Heading, level));
                inlineFrom = h.Length;
            }
            else if (ListRe().Match(line) is { Success: true } l)
            {
                var marker = l.Groups[1];
                spans.Add(new MdSpan(marker.Index, marker.Length, MdStyle.ListMarker, guides.Length));
                inlineFrom = marker.Index + marker.Length;
            }
            Inline(line, inlineFrom, spans);
            result[i] = new MdLine(spans, false, guides);
        }
        return result;
    }

    /// Inline code first (nothing inside it is styled), then ***, **, * — an inner match never overlaps an outer one.
    static void Inline(string line, int from, List<MdSpan> spans)
    {
        var taken = new bool[line.Length];
        bool Free(int start, int length)
        {
            for (var k = start; k < start + length; k++)
                if (taken[k]) return false;
            return true;
        }
        void Take(int start, int length)
        {
            for (var k = start; k < start + length; k++) taken[k] = true;
        }

        // `code` / ``co`de``: a run of N backticks closes at the next run of exactly N.
        var ticks = Backticks().Matches(line).Where(m => m.Index >= from).ToList();
        for (var a = 0; a < ticks.Count; a++)
        {
            var close = ticks.Skip(a + 1).FirstOrDefault(t => t.Length == ticks[a].Length);
            if (close == null) continue;
            var length = close.Index + close.Length - ticks[a].Index;
            spans.Add(new MdSpan(ticks[a].Index, length, MdStyle.InlineCode));
            Take(ticks[a].Index, length);
            a = ticks.IndexOf(close);
        }

        // Links: the brackets and URL are claimed; the title stays free so **bold** inside it still works.
        foreach (Match m in LinkRe().Matches(line, from))
        {
            var text = m.Groups["text"];
            var tail = text.Index + text.Length; // "](url)"
            if (!Free(m.Index, 1) || !Free(tail, m.Index + m.Length - tail)) continue;
            spans.Add(new MdSpan(m.Index, 1, MdStyle.LinkHidden));
            spans.Add(new MdSpan(text.Index, text.Length, MdStyle.LinkText));
            spans.Add(new MdSpan(tail, m.Index + m.Length - tail, MdStyle.LinkHidden));
            Take(m.Index, 1);
            Take(tail, m.Index + m.Length - tail);
        }

        foreach (var (re, style, width) in new[] { (BoldItalicRe(), MdStyle.BoldItalic, 3), (BoldRe(), MdStyle.Bold, 2), (ItalicRe(), MdStyle.Italic, 1) })
            foreach (Match m in re.Matches(line, from))
            {
                if (!Free(m.Index, m.Length)) continue;
                spans.Add(new MdSpan(m.Index, width, MdStyle.Marker));
                spans.Add(new MdSpan(m.Index + width, m.Length - 2 * width, style));
                spans.Add(new MdSpan(m.Index + m.Length - width, width, MdStyle.Marker));
                Take(m.Index, m.Length);
            }
    }

    /// The document's indent step: the smallest leading-space count above zero (2 or 4 in practice), default 2.
    public static int IndentUnit(IEnumerable<string> lines)
    {
        var unit = int.MaxValue;
        foreach (var line in lines)
        {
            var spaces = 0;
            while (spaces < line.Length && line[spaces] == ' ') spaces++;
            if (spaces > 0 && spaces < line.Length && spaces < unit) unit = spaces;
        }
        return unit is int.MaxValue or 1 ? 2 : Math.Min(unit, 8);
    }

    /// Char indexes where a guide is drawn: the start of each full indent level (every `unit` spaces, or each tab).
    public static int[] Guides(string line, int unit)
    {
        var guides = new List<int>();
        var spaces = 0;
        for (var k = 0; k < line.Length; k++)
        {
            if (line[k] == '\t')
            {
                guides.Add(k);
                spaces = 0;
            }
            else if (line[k] == ' ')
            {
                if (spaces % unit == 0) guides.Add(k);
                spaces++;
            }
            else break;
        }
        // Whitespace-only lines draw nothing; a partial level (3 spaces with unit 2) gets no guide for its last step.
        return line.AsSpan().Trim().Length == 0 ? [] : [.. guides.Where(g => LevelComplete(line, g, unit))];
    }

    static bool LevelComplete(string line, int index, int unit)
    {
        if (line[index] == '\t') return true;
        for (var k = index; k < index + unit; k++)
            if (k >= line.Length || line[k] != ' ') return false;
        return true;
    }
}
