using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using EditorCore;

namespace EditorDesktop;

/// Draws a pipe table as a grid: each table line becomes one row control (columns sized across the whole table), the
/// delimiter line a thin rule under the header. A table whose lines hold the caret or a selection shows its source.
/// ponytail: rows are rebuilt on every layout of their line and only the column widths are cached; fine for notes.
sealed class MarkdownTableGenerator(MarkdownModel model, TextEditor editor, Func<string, IBrush> brush) : VisualLineElementGenerator
{
    const double CellPadX = 10, CellPadY = 4, MinColumn = 48;

    object? _stamp;
    readonly Dictionary<int, double[]> _widths = [];

    public override int GetFirstInterestedOffset(int startOffset)
    {
        var line = CurrentContext.VisualLine.FirstDocumentLine;
        if (startOffset > line.Offset || line.Length == 0 || !model.Enabled) return -1;
        return model.Table(CurrentContext.Document, line.LineNumber) is { } t && !model.RevealedRange(t.First + 1, t.Last + 1) ? line.Offset : -1;
    }

    public override VisualLineElement? ConstructElement(int offset)
    {
        var line = CurrentContext.VisualLine.FirstDocumentLine;
        if (model.Table(CurrentContext.Document, line.LineNumber) is not { } row) return null;
        var widths = Widths(row);
        var total = widths.Sum();
        var guide = brush("MdGuide");
        Control control;
        if (row.Kind == TableRowKind.Delimiter)
        {
            control = new Border { Height = 2, Background = guide };
        }
        else
        {
            var grid = new Grid();
            foreach (var w in widths) grid.ColumnDefinitions.Add(new ColumnDefinition(w, GridUnitType.Pixel));
            for (var c = 0; c < widths.Length; c++)
            {
                var cell = new Border
                {
                    Padding = new Thickness(CellPadX, CellPadY), BorderBrush = guide, BorderThickness = new Thickness(c == 0 ? 0 : 1, 0, 0, 0),
                    Background = row.Kind == TableRowKind.Header ? brush("MdCodeBg") : null,
                    Child = Cell(c < row.Cells.Count ? row.Cells[c] : "", row.Kind == TableRowKind.Header, row.Aligns[c], wrap: true),
                };
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
            control = new Border { Child = grid, BorderBrush = guide, BorderThickness = new Thickness(1, row.Kind == TableRowKind.Header ? 1 : 0, 1, row.Kind == TableRowKind.Header ? 0 : 1) };
        }
        control.Width = total + 2;
        control.IsHitTestVisible = false; // clicks reach the text view, which puts the caret there (and so shows the source)
        return new InlineObjectElement(line.Length, control);
    }

    /// Column widths of the table, cached per document version / view width / font. Wider than the view → scaled down (cells wrap).
    double[] Widths(TableRow row)
    {
        var view = CurrentContext.TextView;
        var stamp = (CurrentContext.Document.Version, Math.Round(view.Bounds.Width), editor.FontSize, editor.FontFamily.Name, editor.FontWeight);
        if (!Equals(_stamp, stamp)) { _stamp = stamp; _widths.Clear(); }
        if (_widths.TryGetValue(row.First, out var cached)) return cached;

        var natural = new double[row.Aligns.Count];
        for (var i = row.First; i <= row.Last; i++)
        {
            if (model.TableAt(i) is not { Kind: not TableRowKind.Delimiter } r) continue;
            for (var c = 0; c < natural.Length; c++)
            {
                var text = Cell(c < r.Cells.Count ? r.Cells[c] : "", r.Kind == TableRowKind.Header, r.Aligns[c], wrap: false);
                text.Measure(Size.Infinity);
                natural[c] = Math.Max(natural[c], text.DesiredSize.Width + CellPadX * 2 + 1);
            }
        }
        var available = view.Bounds.Width - 16;
        var sum = natural.Sum();
        if (available > 0 && sum > available)
            for (var c = 0; c < natural.Length; c++) natural[c] = Math.Max(Math.Min(natural[c], MinColumn), natural[c] * available / sum);
        return _widths[row.First] = natural;
    }

    /// A cell's text with the inline styles of the editor (bold, italic, code, link text); markers and link URLs are dropped.
    TextBlock Cell(string text, bool header, TableAlign align, bool wrap)
    {
        var block = new TextBlock
        {
            FontFamily = editor.FontFamily, FontSize = editor.FontSize, FontStyle = editor.FontStyle,
            FontWeight = header ? FontWeight.Bold : editor.FontWeight,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextAlignment = align switch { TableAlign.Center => TextAlignment.Center, TableAlign.Right => TextAlignment.Right, _ => TextAlignment.Left },
        };
        if (text.Length == 0) return block;
        var spans = MarkdownSyntax.Parse(text)[0].Spans;
        var cuts = new SortedSet<int> { 0, text.Length };
        foreach (var s in spans) { cuts.Add(Math.Min(s.Start, text.Length)); cuts.Add(Math.Min(s.Start + s.Length, text.Length)); }
        var bounds = cuts.ToList();
        for (var i = 0; i + 1 < bounds.Count; i++)
        {
            var (a, b) = (bounds[i], bounds[i + 1]);
            var styles = spans.Where(s => s.Start <= a && a < s.Start + s.Length).Select(s => s.Style).ToList();
            if (styles.Any(MarkdownModel.Hides)) continue;
            var run = new Run(text[a..b]);
            if (styles.Contains(MdStyle.Bold) || styles.Contains(MdStyle.BoldItalic)) { run.FontWeight = FontWeight.Bold; run.Foreground = brush("MdBold"); }
            if (styles.Contains(MdStyle.Italic) || styles.Contains(MdStyle.BoldItalic)) run.FontStyle = FontStyle.Italic;
            if (styles.Contains(MdStyle.InlineCode)) { run.Foreground = brush("MdCode"); run.Background = brush("MdCodeBg"); }
            if (styles.Contains(MdStyle.LinkText)) { run.Foreground = brush("Heading"); run.TextDecorations = TextDecorations.Underline; }
            block.Inlines!.Add(run);
        }
        return block;
    }
}
