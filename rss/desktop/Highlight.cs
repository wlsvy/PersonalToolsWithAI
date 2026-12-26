// Highlighter pen over the reader body: the model returns sentences copied from the text (prompts/highlight.md),
// and the reader paints where they occur.
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace RssDesktop;

public static class Highlight
{
    static Highlight()
    {
        // ponytail: self-check instead of a desktop test project; runs in Debug on first use.
        Debug.Assert(BoldParts("a **b c** d") is [("a ", false), ("b c", true), (" d", false)]);
        Debug.Assert(BoldParts("**x**\n**y") is [("x", true), ("\n**y", false)]); // unclosed ** stays literal
        Debug.Assert(BoldParts("** x **") is [("** x **", false)]); // spaces inside the markers: not bold
        Debug.Assert(BoldParts("**a\nb**") is [("**a\nb**", false)]); // bold never spans lines
    }

    /// Translucent amber: readable under dark text on light and light text on dark.
    static readonly IBrush Mark = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xC8, 0x2E));

    /// Where the model's lines occur in text, sorted and merged. Whitespace is ignored when matching, so a line the
    /// model rewrapped still matches; a line it paraphrased doesn't and is skipped.
    // ponytail: exact match only; add fuzzy matching if the model keeps changing punctuation.
    public static List<(int Start, int End)> Ranges(string text, string lines)
    {
        var at = new List<int>(text.Length);
        var flat = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
            if (!char.IsWhiteSpace(text[i])) { at.Add(i); flat.Append(text[i]); }
        var hay = flat.ToString();
        var found = new List<(int Start, int End)>();
        foreach (var raw in lines.Split('\n'))
        {
            var key = string.Concat(raw.Trim().TrimStart('-', '*', '•').Trim().Trim('"', '“', '”').Where(c => !char.IsWhiteSpace(c)));
            if (key.Length < 8) continue; // stray words would paint random spots
            for (var p = hay.IndexOf(key, StringComparison.Ordinal); p >= 0; p = hay.IndexOf(key, p + key.Length, StringComparison.Ordinal))
                found.Add((at[p], at[p + key.Length - 1] + 1));
        }
        var merged = new List<(int Start, int End)>();
        foreach (var r in found.OrderBy(r => r.Start))
            if (merged.Count > 0 && r.Start <= merged[^1].End) merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, r.End));
            else merged.Add(r);
        return merged;
    }

    /// The whole text with the highlighted parts in **bold** (Markdown); bold is closed and reopened at blank lines.
    public static string Markdown(string text, List<(int Start, int End)> ranges)
    {
        var parts = new List<string>();
        foreach (Match p in Regex.Matches(text, @"\S(?:.|\n(?!\s*\n))*", RegexOptions.None))
        {
            int ps = p.Index, pe = p.Index + p.Length, pos = ps;
            var sb = new StringBuilder();
            foreach (var (rs, re) in ranges)
            {
                // Clip to the paragraph, and keep ** off whitespace so Markdown still reads it as bold.
                int s = Math.Max(rs, ps), e = Math.Min(re, pe);
                while (s < e && char.IsWhiteSpace(text[s])) s++;
                while (e > s && char.IsWhiteSpace(text[e - 1])) e--;
                if (s >= e) continue;
                sb.Append(text, pos, s - pos).Append("**").Append(text, s, e - s).Append("**");
                pos = e;
            }
            parts.Add(sb.Append(text, pos, pe - pos).ToString());
        }
        return string.Join("\n\n", parts);
    }

    /// text as runs with the ranges painted; their text joined is text, so EntryBody.Text offsets stay valid.
    public static InlineCollection Runs(string text, List<(int Start, int End)> ranges)
    {
        var runs = new InlineCollection();
        var pos = 0;
        foreach (var (s, e) in ranges)
        {
            if (s > pos) runs.Add(new Run(text[pos..s]));
            runs.Add(new Run(text[s..e]) { Background = Mark });
            pos = e;
        }
        if (pos < text.Length) runs.Add(new Run(text[pos..]));
        return runs;
    }

    /// Markdown text split at **bold** spans (markers dropped). Other Markdown stays as plain text.
    public static List<(string Text, bool Bold)> BoldParts(string md)
    {
        var parts = new List<(string, bool)>();
        var pos = 0;
        foreach (Match m in Regex.Matches(md, @"\*\*(?=\S)([^\n]+?)(?<=\S)\*\*"))
        {
            if (m.Index > pos) parts.Add((md[pos..m.Index], false));
            parts.Add((m.Groups[1].Value, true));
            pos = m.Index + m.Length;
        }
        if (pos < md.Length) parts.Add((md[pos..], false));
        return parts;
    }

    /// The AI panel's Markdown with **bold** rendered; copy commands still read the cached Markdown.
    public static InlineCollection Bold(string md)
    {
        var runs = new InlineCollection();
        foreach (var (text, bold) in BoldParts(md))
            runs.Add(new Run(text) { FontWeight = bold ? FontWeight.Bold : FontWeight.Normal });
        return runs;
    }
}
