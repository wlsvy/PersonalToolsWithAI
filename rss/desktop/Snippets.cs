using System.Diagnostics;

namespace RssDesktop;

/// Question presets from rss/snippets.md (R64): "## name" headings, each followed by the prompt text (any lines).
/// "{selection}" in the text becomes the selected text; without it the selection goes in front.
public static class Snippets
{
    public sealed record Snippet(string Name, string Text);

    static Snippets()
    {
        Debug.Assert(Parse(["설명", "## 뜻", "{selection} 뜻", "", "둘째 줄", "## 빈것", "## 끝", "x"])
            is [("뜻", "{selection} 뜻\n\n둘째 줄"), ("끝", "x")]);
        Debug.Assert(Question("{selection}란?", "HBM") == "HBM란?");
        Debug.Assert(Question("설명해줘", "HBM") == "\"HBM\"\n\n설명해줘");
    }

    static readonly string FilePath = Keywords.FindFile("snippets.md");
    static DateTime _stamp;
    static List<Snippet> _all = [];

    public static List<Snippet> All
    {
        get
        {
            var stamp = File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : default;
            if (stamp != _stamp)
            {
                _stamp = stamp;
                _all = stamp == default ? [] : Parse(File.ReadAllLines(FilePath));
            }
            return _all;
        }
    }

    public static List<Snippet> Parse(IEnumerable<string> lines)
    {
        var raw = new List<(string Name, List<string> Lines)>();
        foreach (var line in lines)
            if (line.StartsWith("## ")) raw.Add((line[3..].Trim(), []));
            else if (raw.Count > 0) raw[^1].Lines.Add(line); // text before the first heading is the file's own help
        return [.. raw.Select(s => new Snippet(s.Name, string.Join("\n", s.Lines).Trim())).Where(s => s.Name != "" && s.Text != "")];
    }

    public static string Question(string text, string selection) =>
        text.Contains("{selection}") ? text.Replace("{selection}", selection) : $"\"{selection}\"\n\n{text}";
}
