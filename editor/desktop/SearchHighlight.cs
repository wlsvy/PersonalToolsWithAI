using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using EditorCore;

namespace EditorDesktop;

/// Behind the text: every match of the vim search (/ ? n N) in the visible lines.
sealed class SearchHighlight(VimEngine vim, Func<IBrush> brush) : IBackgroundRenderer
{
    public KnownLayer Layer => KnownLayer.Selection;

    public void Draw(TextView textView, DrawingContext context)
    {
        if (vim.Highlight is not { Length: > 0 } pattern || textView.Document is not { } doc || !textView.VisualLinesValid || textView.VisualLines.Count == 0) return;
        var (start, end) = (textView.VisualLines[0].FirstDocumentLine.Offset, textView.VisualLines[^1].LastDocumentLine.EndOffset);
        var text = doc.GetText(start, end - start);
        var fill = brush();
        var cmp = pattern.Any(char.IsUpper) ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase; // same rule as VimEngine.FindMatch
        for (var at = 0; (at = text.IndexOf(pattern, at, cmp)) >= 0; at += pattern.Length)
        {
            var seg = new TextSegment { StartOffset = start + at, Length = pattern.Length };
            foreach (var r in BackgroundGeometryBuilder.GetRectsForSegment(textView, seg))
                context.DrawRectangle(fill, null, new Rect(r.Position, r.Size), 2, 2);
        }
    }
}
