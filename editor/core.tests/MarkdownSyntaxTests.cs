using EditorCore;
using Xunit;

public class MarkdownSyntaxTests
{
    static IReadOnlyList<MdSpan> Spans(string line) => MarkdownSyntax.Parse(line)[0].Spans;

    static List<(string Text, MdStyle Style)> Styled(string line) =>
        Spans(line).OrderBy(s => s.Start).Select(s => (line.Substring(s.Start, s.Length), s.Style)).ToList();

    [Fact]
    public void HeadingSplitsMarkerAndText()
    {
        var spans = Spans("## Title");
        Assert.Equal([new MdSpan(0, 3, MdStyle.HeadingMarker, 2), new MdSpan(3, 5, MdStyle.Heading, 2)], spans);
        Assert.Empty(Spans("#hashtag")); // needs a space after #
        Assert.Empty(Spans("####### seven"));
    }

    [Fact]
    public void BoldItalicAndMarkers()
    {
        Assert.Equal(
            [("**", MdStyle.Marker), ("bold", MdStyle.Bold), ("**", MdStyle.Marker), ("_", MdStyle.Marker), ("it", MdStyle.Italic), ("_", MdStyle.Marker)],
            Styled("**bold** and _it_").Where(x => x.Text.Trim().Length > 0).ToList());
        Assert.Equal([("***", MdStyle.Marker), ("both", MdStyle.BoldItalic), ("***", MdStyle.Marker)], Styled("***both***"));
    }

    [Fact]
    public void NoEmphasisInsideWordsOrCode()
    {
        Assert.Empty(Spans("snake_case_name and 2 * 3 * 4"));
        Assert.Equal([("`**x**`", MdStyle.InlineCode)], Styled("`**x**`"));
        Assert.Equal([("``a`b``", MdStyle.InlineCode)], Styled("``a`b``"));
    }

    [Fact]
    public void LinksSplitIntoHiddenPartsAndTitle()
    {
        Assert.Equal(
            [("[", MdStyle.LinkHidden), ("문서", MdStyle.LinkText), ("](https://a.com/x?y=1 \"tip\")", MdStyle.LinkHidden)],
            Styled("see [문서](https://a.com/x?y=1 \"tip\")").ToList());
        Assert.Empty(Spans("![img](https://a.com/i.png)"));      // images are not links here
        Assert.DoesNotContain(Spans("`[x](https://in.code)`"), s => s.Style != MdStyle.InlineCode);
        Assert.Contains(("bold", MdStyle.Bold), Styled("[**bold**](https://a.com)")); // emphasis in the title
    }

    [Fact]
    public void ListMarkersWithDepth()
    {
        var lines = MarkdownSyntax.Parse("- a\n  - b\n    1. c\n* not italic*");
        Assert.Equal(new MdSpan(0, 1, MdStyle.ListMarker, 0), lines[0].Spans[0]);
        Assert.Equal(new MdSpan(2, 1, MdStyle.ListMarker, 1), lines[1].Spans[0]);
        Assert.Equal(new MdSpan(4, 2, MdStyle.ListMarker, 2), lines[2].Spans[0]);
        Assert.Equal(MdStyle.ListMarker, lines[3].Spans[0].Style);
    }

    [Fact]
    public void FencedCodeIsOneBlockWithoutInlineStyles()
    {
        var lines = MarkdownSyntax.Parse("```cs\nvar **x** = 1;\n```\n**after**");
        Assert.Equal([MdStyle.CodeFence, MdStyle.CodeBlock, MdStyle.CodeFence], lines.Take(3).Select(l => l.Spans[0].Style));
        Assert.All(lines.Take(3), l => Assert.True(l.InCode));
        Assert.False(lines[3].InCode);
        Assert.Equal(MdStyle.Bold, lines[3].Spans[1].Style);
    }

    [Fact]
    public void IndentUnitAndGuides()
    {
        Assert.Equal(4, MarkdownSyntax.IndentUnit(["a", "    b", "        c"]));
        Assert.Equal(2, MarkdownSyntax.IndentUnit(["a", "  b"]));
        Assert.Equal(2, MarkdownSyntax.IndentUnit(["no indent"]));
        Assert.Equal([0, 2], MarkdownSyntax.Guides("    x", 2));
        Assert.Equal([0], MarkdownSyntax.Guides("   x", 2)); // 3 spaces: one full level
        Assert.Equal([0, 1], MarkdownSyntax.Guides("\t\tx", 4));
        Assert.Empty(MarkdownSyntax.Guides("    ", 2));
    }
}
