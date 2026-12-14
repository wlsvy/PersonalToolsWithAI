using EditorCore;
using Xunit;

public class MarkdownImagesTests
{
    [Fact]
    public void FindsLinksWithLineAltAndTitle()
    {
        var links = MarkdownImages.Find("# t\n![cat](https://a.com/c.png)\ntext ![](http://b.com/d.jpg \"title\") and ![x](<https://c.com/a b.png>)");
        Assert.Equal(
            [new ImageLink(2, "https://a.com/c.png", "cat"), new ImageLink(3, "http://b.com/d.jpg", ""), new ImageLink(3, "https://c.com/a b.png", "x")],
            links);
    }

    [Fact]
    public void SkipsCodeFencesInlineCodeAndReferenceStyle()
    {
        var text = "```\n![a](https://in.fence/a.png)\n```\n`![b](https://in.code/b.png)`\n![c][ref]\n~~~md\n![d](https://tilde/d.png)\n~~~\n![e](https://ok/e.png)";
        Assert.Equal([new ImageLink(9, "https://ok/e.png", "e")], MarkdownImages.Find(text));
    }

    [Fact]
    public void HandlesWindowsLineBreaks() =>
        Assert.Equal([new ImageLink(2, "https://a/b.png", "")], MarkdownImages.Find("a\r\n![](https://a/b.png)\r\n"));

    [Fact]
    public void NearestPrefersCloserThenAbove()
    {
        var links = new[] { new ImageLink(2, "a", ""), new ImageLink(10, "b", ""), new ImageLink(14, "c", "") };
        Assert.Equal(0, MarkdownImages.Nearest(links, 1));
        Assert.Equal(1, MarkdownImages.Nearest(links, 9));
        Assert.Equal(1, MarkdownImages.Nearest(links, 12)); // tie 10 vs 14 → above
        Assert.Equal(2, MarkdownImages.Nearest(links, 40));
        Assert.Equal(-1, MarkdownImages.Nearest([], 3));
    }

    [Theory]
    [InlineData("https://a.com/x.png", true)]
    [InlineData("http://a.com/x.png", true)]
    [InlineData("images/x.png", false)]
    [InlineData("file:///x.png", false)]
    public void TellsWebLinks(string url, bool web) => Assert.Equal(web, MarkdownImages.IsWeb(url));
}
