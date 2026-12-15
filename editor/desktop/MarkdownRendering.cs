using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using EditorCore;

namespace EditorDesktop;

/// Parsed markdown for the shown document, recomputed when the document version changes (editor/docs/rendering.md).
/// shortcut: reparses the whole text on every edit; fine for notes, upgrade to per-line incremental if long files lag.
sealed class MarkdownModel(Func<bool> enabled)
{
    TextDocument? _document;
    ITextSourceVersion? _version;
    IReadOnlyList<MdLine> _lines = [];

    public bool Enabled => enabled();

    public MdLine? Line(TextDocument document, int lineNumber)
    {
        if (_document != document || _version == null || !_version.Equals(document.Version))
        {
            _document = document;
            _version = document.Version;
            _lines = MarkdownSyntax.Parse(document.Text);
        }
        return lineNumber - 1 < _lines.Count ? _lines[lineNumber - 1] : null;
    }

    /// Lines that show their source as typed: the caret line and lines under a selection (anti-conceal).
    public Func<int, bool> Revealed { get; set; } = _ => false;

    /// True when offset is inside text that is not drawn right now (a concealed link URL).
    public bool IsConcealed(TextDocument document, int offset)
    {
        if (!Enabled || offset < 0 || offset > document.TextLength) return false;
        var line = document.GetLineByOffset(offset);
        if (Revealed(line.LineNumber) || Line(document, line.LineNumber) is not { } md) return false;
        var column = offset - line.Offset;
        return md.Spans.Any(s => Hides(s.Style) && column >= s.Start && column < s.Start + s.Length);
    }

    /// What is concealed off the caret line: link brackets + URL, and the ** / * / _ around emphasis (E26).
    public static bool Hides(MdStyle style) => style is MdStyle.LinkHidden or MdStyle.Marker;

    /// What the concealer replaces: Hides, plus the "## " of a heading, which keeps its width as blank space so the title
    /// stays where it was (the caret and vim motions still treat it as ordinary text; see IsConcealed).
    public static bool Conceals(MdStyle style) => Hides(style) || style == MdStyle.HeadingMarker;
}

/// Conceals "[" and "](url)" of links on every line except revealed ones, so only the title shows.
/// The document keeps the full text; the vim engine and the file never see the difference.
sealed class MarkdownConcealer(MarkdownModel model) : VisualLineElementGenerator
{
    public override int GetFirstInterestedOffset(int startOffset)
    {
        var line = CurrentContext.VisualLine.FirstDocumentLine;
        if (!model.Enabled || model.Revealed(line.LineNumber) || model.Line(CurrentContext.Document, line.LineNumber) is not { } md) return -1;
        var first = -1;
        foreach (var s in md.Spans) // spans are grouped by kind, not sorted: take the nearest one
            if (MarkdownModel.Conceals(s.Style) && line.Offset + s.Start >= startOffset && (first < 0 || line.Offset + s.Start < first))
                first = line.Offset + s.Start;
        return first;
    }

    public override VisualLineElement? ConstructElement(int offset)
    {
        var line = CurrentContext.VisualLine.FirstDocumentLine;
        var md = model.Line(CurrentContext.Document, line.LineNumber);
        var span = md?.Spans.FirstOrDefault(s => MarkdownModel.Conceals(s.Style) && line.Offset + s.Start == offset);
        return span is { Length: > 0 } s ? new ConcealedElement(s.Length, s.Style == MdStyle.HeadingMarker ? new string(' ', s.Length) : "​") : null;
    }

    // A zero-width space stands in for the hidden text (AvaloniaEdit 12 throws on an empty FormattedTextElement text).
    // Heading markers are replaced by as many spaces instead, so the title keeps its indentation.
    sealed class ConcealedElement(int documentLength, string text) : FormattedTextElement(text, documentLength);
}

/// Text styles: heading sizes, bold / italic, dimmed markers, inline code, list markers. Layout-affecting changes
/// (size, weight) live here because AvaloniaEdit lays out lines after colorizers run.
sealed class MarkdownColorizer(MarkdownModel model, Func<string, IBrush> brush) : DocumentColorizingTransformer
{
    static readonly double[] HeadingScale = [1.6, 1.35, 1.15, 1.05, 1.0, 1.0];

    protected override void ColorizeLine(DocumentLine line)
    {
        if (!model.Enabled || model.Line(CurrentContext.Document, line.LineNumber) is not { } md) return;
        foreach (var s in md.Spans)
        {
            var start = line.Offset + s.Start;
            var end = Math.Min(start + s.Length, line.EndOffset);
            if (end <= start) continue;
            ChangeLinePart(start, end, e =>
            {
                var p = e.TextRunProperties;
                switch (s.Style)
                {
                    case MdStyle.Heading:
                    case MdStyle.HeadingMarker:
                        p.SetFontRenderingEmSize(p.FontRenderingEmSize * HeadingScale[s.Level - 1]);
                        p.SetTypeface(With(p.Typeface, FontWeight.Bold));
                        p.SetForegroundBrush(brush(s.Style == MdStyle.HeadingMarker ? "Muted" : "MdHeading"));
                        break;
                    case MdStyle.Bold:
                        p.SetTypeface(With(p.Typeface, FontWeight.Bold));
                        p.SetForegroundBrush(brush("MdBold"));
                        break;
                    case MdStyle.Italic:
                        p.SetTypeface(With(p.Typeface, style: FontStyle.Italic));
                        break;
                    case MdStyle.BoldItalic:
                        p.SetTypeface(With(p.Typeface, FontWeight.Bold, FontStyle.Italic));
                        p.SetForegroundBrush(brush("MdBold"));
                        break;
                    case MdStyle.Marker:
                    case MdStyle.CodeFence:
                        p.SetForegroundBrush(brush("Muted"));
                        break;
                    case MdStyle.InlineCode:
                        p.SetForegroundBrush(brush("MdCode"));
                        p.SetBackgroundBrush(brush("MdCodeBg"));
                        break;
                    case MdStyle.LinkText:
                        p.SetForegroundBrush(brush("Heading"));
                        p.SetTextDecorations(TextDecorations.Underline);
                        break;
                    case MdStyle.LinkHidden: // only drawn on revealed lines
                        p.SetForegroundBrush(brush("Muted"));
                        break;
                    case MdStyle.ListMarker:
                        p.SetForegroundBrush(brush("Heading"));
                        p.SetTypeface(With(p.Typeface, FontWeight.Bold));
                        break;
                }
            });
        }
    }

    static Typeface With(Typeface t, FontWeight? weight = null, FontStyle? style = null) =>
        new(t.FontFamily, style ?? t.Style, weight ?? t.Weight, t.Stretch);
}

/// Behind the text: full-width bands for headings (one color per level, MdH1Bg…MdH6Bg) and fenced code blocks,
/// and thin indent guides.
sealed class MarkdownBackground(MarkdownModel model, Func<string, IBrush> brush) : IBackgroundRenderer
{
    public KnownLayer Layer => KnownLayer.Background;

    /// Heading band: the level's color at the left blends into the same color turned 40° around the hue wheel at the right.
    static IBrush Blend(IBrush solid)
    {
        if (solid is not ISolidColorBrush s) return solid;
        var hsv = s.Color.ToHsv();
        var other = new HsvColor(hsv.A, (hsv.H + 40) % 360, hsv.S, hsv.V).ToRgb();
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = [new GradientStop(s.Color, 0), new GradientStop(other, 1)],
        };
    }

    public void Draw(TextView textView, DrawingContext ctx)
    {
        if (!model.Enabled || textView.Document is not { } document || !textView.VisualLinesValid) return;
        var codeBg = brush("MdCodeBg");
        var guide = new Pen(brush("MdGuide"), 1);
        foreach (var visual in textView.VisualLines)
        {
            if (model.Line(document, visual.FirstDocumentLine.LineNumber) is not { } md) continue;
            var top = visual.VisualTop - textView.ScrollOffset.Y;
            var band = new Rect(0, top, textView.Bounds.Width, visual.Height);
            if (md.InCode) ctx.FillRectangle(codeBg, band);
            else if (md.Spans is [{ Style: MdStyle.HeadingMarker, Level: var level }, ..])
                ctx.DrawRectangle(Blend(brush($"MdH{level}Bg")), null, new RoundedRect(new Rect(3, top + 1, Math.Max(0, band.Width - 6), Math.Max(0, band.Height - 2)), 7));
            foreach (var column in md.Guides)
            {
                // +0.5: crisp 1px line on the pixel grid.
                var x = Math.Round(visual.GetVisualPosition(column, VisualYPosition.LineTop).X - textView.ScrollOffset.X) + 0.5;
                ctx.DrawLine(guide, new Point(x, top), new Point(x, top + visual.Height));
            }
        }
    }
}
