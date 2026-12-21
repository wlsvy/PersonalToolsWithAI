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
    TableRow?[] _tables = [];

    public bool Enabled => enabled();

    void Ensure(TextDocument document)
    {
        if (_document == document && _version != null && _version.Equals(document.Version)) return;
        _document = document;
        _version = document.Version;
        var text = document.Text;
        _lines = MarkdownSyntax.Parse(text);
        _tables = MarkdownTable.Find(text, _lines);
    }

    public MdLine? Line(TextDocument document, int lineNumber)
    {
        Ensure(document);
        return lineNumber - 1 < _lines.Count ? _lines[lineNumber - 1] : null;
    }

    /// The pipe-table row on this line, or null.
    public TableRow? Table(TextDocument document, int lineNumber)
    {
        Ensure(document);
        return lineNumber >= 1 && lineNumber <= _tables.Length ? _tables[lineNumber - 1] : null;
    }

    /// Row of the table at a 0-based line index (the generator walks a whole table to size its columns).
    public TableRow? TableAt(int index) => index >= 0 && index < _tables.Length ? _tables[index] : null;

    public bool HasTables => _tables.Any(t => t != null);

    /// True when the caret or a selection touches any of lines first..last (1-based): a table shows its source as a whole.
    public Func<int, int, bool> RevealedRange { get; set; } = (_, _) => false;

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

    /// What the concealer replaces: Hides, plus the "## " of a heading, which collapses to a uniform 2-space gap for the
    /// left indicator bar so all heading levels align cleanly without stair-stepping (caret/vim still see raw text).
    public static bool Conceals(MdStyle style) => Hides(style) || style == MdStyle.HeadingMarker;
}

/// Conceals "[" and "](url)" of links and emphasis markers on every line except revealed ones, and replaces "## " with
/// a uniform 2-space slot where MarkdownBackground draws the left heading indicator bar.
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
        return span is { Length: > 0 } s ? new ConcealedElement(s.Length, s.Style == MdStyle.HeadingMarker ? "  " : "​") : null;
    }

    // A zero-width space stands in for hidden inline syntax (AvaloniaEdit 12 throws on an empty FormattedTextElement text).
    // Heading markers become a fixed 2-space margin so the left indicator bar sits cleanly beside every heading level.
    sealed class ConcealedElement(int documentLength, string text) : FormattedTextElement(text, documentLength);
}

/// Text styles: heading sizes, bold / italic, dimmed markers, inline code, list markers. Layout-affecting changes
/// (size, weight) live here because AvaloniaEdit lays out lines after colorizers run.
sealed class MarkdownColorizer(MarkdownModel model, Func<string, IBrush> brush) : DocumentColorizingTransformer
{
    static readonly double[] HeadingScale = [1.6, 1.35, 1.15, 1.05, 1.0, 1.0];
    static readonly double[] MarkerAlpha = [0.85, 0.72, 0.58, 0.46, 0.38, 0.32];

    static IBrush Tinted(IBrush source, double alpha) =>
        source is ISolidColorBrush s
            ? new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(Math.Round(s.Color.A * alpha), 0, 255), s.Color.R, s.Color.G, s.Color.B))
            : source;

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
                        var level = Math.Clamp(s.Level, 1, 6);
                        p.SetFontRenderingEmSize(p.FontRenderingEmSize * HeadingScale[level - 1]);
                        p.SetTypeface(With(p.Typeface, FontWeight.Bold));
                        p.SetForegroundBrush(s.Style == MdStyle.HeadingMarker
                            ? Tinted(brush("Heading"), MarkerAlpha[level - 1])
                            : brush("MdHeading"));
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

/// Behind the text: single-tone left indicator bars + fading H1/H2 bottom rules for headings (E34), full-width bands
/// for fenced code blocks, and thin indent guides.
sealed class MarkdownBackground(MarkdownModel model, Func<string, IBrush> brush) : IBackgroundRenderer
{
    public KnownLayer Layer => KnownLayer.Background;

    static readonly double[] BarWidth = [3.8, 3.2, 2.6, 2.2, 2.0, 2.0];
    static readonly double[] BarAlpha = [0.95, 0.78, 0.58, 0.42, 0.32, 0.26];
    static readonly double[] BarInset = [3.5, 4.0, 4.8, 5.2, 5.6, 6.0];

    static Color WithAlpha(Color c, double alpha) =>
        Color.FromArgb((byte)Math.Clamp(Math.Round(alpha * 255), 0, 255), c.R, c.G, c.B);

    static void DrawHeadingChrome(DrawingContext ctx, Rect band, double scrollX, int rawLevel, bool revealed, Color accent)
    {
        var level = Math.Clamp(rawLevel, 1, 6);
        var x0 = 1.5 - scrollX;

        // Left vertical indicator bar in the concealed "## " slot; unfolds into colored "#" glyphs when the caret enters the line.
        if (!revealed)
        {
            var w = BarWidth[level - 1];
            var inset = BarInset[level - 1];
            var bottomGap = level <= 2 ? 2.0 : 0.0; // crisp breathing gap above the H1/H2 bottom rule
            var h = Math.Max(6, band.Height - inset * 2 - bottomGap);
            var barRect = new Rect(x0, band.Top + inset, w, h);
            ctx.DrawRectangle(new SolidColorBrush(WithAlpha(accent, BarAlpha[level - 1])), null, new RoundedRect(barRect, w * 0.5));
        }

        // Subtle left-to-right fading bottom divider for H1 and H2 only.
        if (level <= 2)
        {
            var spanWidth = Math.Max(0, (band.Width - 4) * (level == 1 ? 0.88 : 0.68));
            if (spanWidth > 8)
            {
                var peak = level == 1 ? 0.46 : 0.32;
                var y = Math.Round(band.Bottom) - 0.5;
                var ruleBrush = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(x0, y, RelativeUnit.Absolute),
                    EndPoint = new RelativePoint(x0 + spanWidth, y, RelativeUnit.Absolute),
                    GradientStops =
                    [
                        new GradientStop(WithAlpha(accent, peak), 0),
                        new GradientStop(WithAlpha(accent, peak * 0.52), 0.45),
                        new GradientStop(WithAlpha(accent, 0), 1),
                    ],
                };
                var thickness = level == 1 ? 1.3 : 1.0;
                ctx.DrawLine(new Pen(ruleBrush, thickness, lineCap: PenLineCap.Round), new Point(x0, y), new Point(x0 + spanWidth, y));
            }
        }
    }

    public void Draw(TextView textView, DrawingContext ctx)
    {
        if (!model.Enabled || textView.Document is not { } document || !textView.VisualLinesValid) return;
        var codeBg = brush("MdCodeBg");
        var guide = new Pen(brush("MdGuide"), 1);
        var accent = brush("Heading") is ISolidColorBrush sb ? sb.Color : Color.FromRgb(0x2F, 0x6F, 0xD0);
        foreach (var visual in textView.VisualLines)
        {
            var lineNumber = visual.FirstDocumentLine.LineNumber;
            if (model.Line(document, lineNumber) is not { } md) continue;
            var top = visual.VisualTop - textView.ScrollOffset.Y;
            var band = new Rect(0, top, textView.Bounds.Width, visual.Height);
            if (md.InCode) ctx.FillRectangle(codeBg, band);
            else if (md.Spans is [{ Style: MdStyle.HeadingMarker, Level: var level }, ..])
                DrawHeadingChrome(ctx, band, textView.ScrollOffset.X, level, model.Revealed(lineNumber), accent);
            foreach (var column in md.Guides)
            {
                // +0.5: crisp 1px line on the pixel grid.
                var x = Math.Round(visual.GetVisualPosition(column, VisualYPosition.LineTop).X - textView.ScrollOffset.X) + 0.5;
                ctx.DrawLine(guide, new Point(x, top), new Point(x, top + visual.Height));
            }
        }
    }
}
