using EditorCore;

public class MarkdownOutlineTests
{
    [Fact]
    public void ListsAtxHeadingsAndSkipsCodeFences()
    {
        var text = "# One\r\ntext\n```\n# not a heading\n```\n## Two ##\n#nospace\n####### seven\n    # indented\n### 한글 제목";
        var h = MarkdownOutline.Find(text);
        Assert.Equal([new Heading(1, "One", 1), new Heading(2, "Two", 6), new Heading(3, "한글 제목", 10)], h);
    }

    [Fact]
    public void StickyPinsTheParentChainOfTheTopLine()
    {
        var h = MarkdownOutline.Find("# A\n## B\n### C\ntext\n## D\ntext\n# E");
        string[] Titles(int top) => MarkdownOutline.Sticky(h, top).Select(x => x.Title).ToArray();
        Assert.Equal(["A", "B", "C"], Titles(4)); // under C
        Assert.Equal(["A", "B"], Titles(3));      // C is the top line: only parents
        Assert.Equal(["A", "D"], Titles(6));      // B and C are closed by D
        Assert.Empty(Titles(7));                  // E is top level and visible
        Assert.Equal(["B", "C"], MarkdownOutline.Sticky(h, 4, max: 2).Select(x => x.Title));
    }

    [Fact]
    public void CurrentIsTheLastHeadingAtOrAboveTheCaret()
    {
        var h = MarkdownOutline.Find("a\n# A\nb\n## B\nc");
        Assert.Equal(-1, MarkdownOutline.Current(h, 1));
        Assert.Equal(0, MarkdownOutline.Current(h, 2));
        Assert.Equal(0, MarkdownOutline.Current(h, 3));
        Assert.Equal(1, MarkdownOutline.Current(h, 4));
        Assert.Equal(1, MarkdownOutline.Current(h, 5));
    }
}
