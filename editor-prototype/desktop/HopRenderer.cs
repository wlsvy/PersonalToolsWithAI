using System.Globalization;
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using EditorCore;

namespace EditorDesktop;

/// Draws the engine's hop labels over the text (yellow, like the rss reader's hop). Only the untyped rest of
/// each label that still matches is shown.
sealed class HopRenderer(VimEngine vim) : IBackgroundRenderer
{
    static readonly IBrush Background = new SolidColorBrush(Color.Parse("#FDE047"));
    static readonly Typeface Bold = new(FontFamily.Default, weight: FontWeight.Bold);

    public KnownLayer Layer => KnownLayer.Caret;

    public void Draw(TextView textView, DrawingContext context)
    {
        if (vim.Hop is not { } hop || textView.Document is not { } doc) return;
        var size = Math.Max(9, (textView.DefaultLineHeight) * 0.75);
        foreach (var (label, offset) in hop)
        {
            if (!label.StartsWith(vim.HopTyped, StringComparison.Ordinal)) continue;
            var at = textView.GetVisualPosition(new TextViewPosition(doc.GetLocation(offset)), VisualYPosition.LineTop) - textView.ScrollOffset;
            var text = new FormattedText(label[vim.HopTyped.Length..], CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, size, Brushes.Black);
            context.DrawRectangle(Background, null, new Rect(at, new Size(text.Width + 4, textView.DefaultLineHeight)), 3, 3);
            context.DrawText(text, at + new Point(2, (textView.DefaultLineHeight - text.Height) / 2));
        }
    }
}
