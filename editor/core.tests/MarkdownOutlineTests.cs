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
