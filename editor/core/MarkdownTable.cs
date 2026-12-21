using System.Text;

namespace EditorCore;

public enum TableAlign { Left, Center, Right }
public enum TableRowKind { Header, Delimiter, Body }

/// One line of a GFM pipe table. First / Last are the 0-based line indexes of the whole table (header … last body row);
/// Aligns come from the delimiter row and are the same for every row of the table. Delimiter rows have no cells.
public sealed record TableRow(TableRowKind Kind, IReadOnlyList<string> Cells, IReadOnlyList<TableAlign> Aligns, int First, int Last);

/// Finds pipe tables: a header line, a delimiter line ("|---|:-:|") with the same number of cells, then body lines
/// that hold a "|" until the first blank line. Lines inside fenced code are never part of a table.
public static class MarkdownTable
{
    /// One entry per line of text: the table row it belongs to, or null.
    public static TableRow?[] Find(string text, IReadOnlyList<MdLine> syntax)
    {
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++) lines[i] = lines[i].TrimEnd('\r');
        var result = new TableRow?[lines.Length];
        if (syntax.Count != lines.Length) return result;
        for (var i = 0; i < lines.Length - 1;)
        {
            if (!syntax[i].InCode && !syntax[i + 1].InCode && lines[i].Contains('|')
                && Aligns(lines[i + 1]) is { } aligns && Split(lines[i]).Count == aligns.Count)
            {
                var last = i + 1;
                while (last + 1 < lines.Length && !syntax[last + 1].InCode && lines[last + 1].Contains('|')) last++;
                result[i] = new TableRow(TableRowKind.Header, Split(lines[i]), aligns, i, last);
                result[i + 1] = new TableRow(TableRowKind.Delimiter, [], aligns, i, last);
                for (var j = i + 2; j <= last; j++) result[j] = new TableRow(TableRowKind.Body, Split(lines[j]), aligns, i, last);
                i = last + 1;
            }
            else i++;
        }
        return result;
    }

    /// The alignments of a delimiter line, or null when the line is not one.
    static List<TableAlign>? Aligns(string line)
    {
        if (!line.Contains('|')) return null;
        var aligns = new List<TableAlign>();
        foreach (var cell in Split(line))
        {
            var core = cell.TrimStart(':').TrimEnd(':');
            if (core.Length == 0 || core.Any(c => c != '-')) return null;
            var (left, right) = (cell.StartsWith(':'), cell.EndsWith(':'));
            aligns.Add(left && right ? TableAlign.Center : right ? TableAlign.Right : TableAlign.Left);
        }
        return aligns;
    }

    /// Cells of one line: outer pipes dropped, "\|" kept as a literal pipe, each cell trimmed.
    public static List<string> Split(string line)
    {
        var s = line.Trim();
        if (s.StartsWith('|')) s = s[1..];
        if (s.EndsWith('|') && !s.EndsWith("\\|")) s = s[..^1];
        var cells = new List<string>();
        var cell = new StringBuilder();
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == '|') { cell.Append('|'); i++; }
            else if (s[i] == '|') { cells.Add(cell.ToString().Trim()); cell.Clear(); }
            else cell.Append(s[i]);
        }
        cells.Add(cell.ToString().Trim());
        return cells;
    }
}
