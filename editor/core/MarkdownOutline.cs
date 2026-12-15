namespace EditorCore;

public readonly record struct Heading(int Level, string Title, int Line);

/// Headings of a markdown text for the table-of-contents panel. ATX headings only ("# title"); fenced code is skipped.
/// ponytail: setext headings (=== / ---) are not listed.
public static class MarkdownOutline
{
    public static List<Heading> Find(string text)
    {
        var found = new List<Heading>();
        string? fence = null;
        var line = 0;
        foreach (var raw in text.Split('\n'))
        {
            line++;
            var s = raw.TrimEnd('\r');
            var trimmed = s.TrimStart();
            var mark = trimmed.StartsWith("```", StringComparison.Ordinal) ? "```" : trimmed.StartsWith("~~~", StringComparison.Ordinal) ? "~~~" : null;
            if (fence == null && mark != null) { fence = mark; continue; }
            if (fence != null)
            {
                if (mark == fence) fence = null;
                continue;
            }
            if (s.Length - trimmed.Length > 3) continue; // indented code
            var level = 0;
            while (level < trimmed.Length && trimmed[level] == '#') level++;
            if (level is < 1 or > 6 || level >= trimmed.Length || trimmed[level] != ' ') continue;
            var title = trimmed[level..].Trim().TrimEnd('#').Trim();
            if (title.Length > 0) found.Add(new Heading(level, title, line));
        }
        return found;
    }

    /// The heading the caret is under: the last one at or above its line; -1 before the first heading.
    public static int Current(IReadOnlyList<Heading> headings, int caretLine)
    {
        var index = -1;
        for (var i = 0; i < headings.Count && headings[i].Line <= caretLine; i++) index = i;
        return index;
    }
}
