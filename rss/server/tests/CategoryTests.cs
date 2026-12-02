using System.Text;
using static RssServer.Tests.Helpers;

namespace RssServer.Tests;

public class CategoryTests
{
    [Fact]
    public void NestedOpmlFoldersBecomePathsAndRoundTrip()
    {
        const string xml = """
            <opml version="1.0"><body>
              <outline text="Pictures"><outline text="space"><outline text="APOD" xmlUrl="https://a.example/rss" /></outline></outline>
              <outline text="tech"><outline text="T" xmlUrl="https://t.example/rss" /></outline>
              <outline text="Loose" xmlUrl="https://l.example/rss" />
            </body></opml>
            """;
        var items = Opml.Parse(new MemoryStream(Encoding.UTF8.GetBytes(xml)));
        Assert.Equal(["Pictures/space", "tech", ""], items.Select(i => i.Category));

        var buf = new MemoryStream();
        Opml.Write(buf, "t", items);
        buf.Position = 0;
        Assert.Equal(items, Opml.Parse(buf));
    }

    [Fact]
    public void CategoryFilterRenameAndReadAllCoverSubfolders()
    {
        using var tmp = new TempDir();
        var st = new SqliteStore(tmp.File("t.db"));
        var a = st.AddFeed("https://a.example/rss", "space");
        var b = st.AddFeed("https://b.example/rss", "space/deep");
        var c = st.AddFeed("https://c.example/rss", "spacex"); // prefix but not a subfolder
        foreach (var f in new[] { a, b, c }) st.UpsertEntries(f.Id, [new Entry(0, f.Id, "g", "", f.Url, "", 1, false, false, null, "https://img.example/x.jpg")]);

        List<string> Titles(string cat) => [.. st.ListEntries(new EntryFilter(null, false, false, 10, null, cat)).Select(e => e.Title).Order()];
        Assert.Equal([a.Url, b.Url], Titles("space"));
        Assert.Equal("https://img.example/x.jpg", st.ListEntries(new EntryFilter(c.Id, false, false, 10, null)).Single().Image);

        Assert.Equal(2, st.RenameCategory("space", "Pictures/space"));
        Assert.Equal(["Pictures/space", "Pictures/space/deep", "spacex"], st.ListFeeds().Select(f => f.Category).Order());
        Assert.Equal([a.Url, b.Url], Titles("Pictures"));

        Assert.Equal(2, st.RenameCategory("Pictures/space", ""));
        Assert.Equal(["", "deep", "spacex"], st.ListFeeds().Select(f => f.Category).Order());
        st.SetCategory(a.Id, "Pictures");
        st.SetCategory(b.Id, "Pictures/deep");

        List<string> Without(params string[] ex) => [.. st.ListEntries(new EntryFilter(null, false, false, 10, null, Exclude: ex)).Select(e => e.Title)];
        Assert.Equal([c.Url], Without("Pictures"));
        Assert.Equal([a.Url, b.Url], Without("spacex").Order());
        Assert.Equal([a.Url], Without("Pictures/deep", "spacex"));

        st.MarkAllRead(null, exclude: ["Pictures"]);
        Assert.Equal([a.Url, b.Url], st.ListEntries(new EntryFilter(null, true, false, 10, null)).Select(e => e.Title).Order());
        foreach (var e in st.ListEntries(new EntryFilter(null, false, false, 10, null))) st.UpdateEntry(e.Id, false, null);

        st.MarkAllRead(null, "Pictures");
        Assert.Equal([c.Url], st.ListEntries(new EntryFilter(null, true, false, 10, null)).Select(e => e.Title));
        Assert.Equal("a/b", Api.Category(" a / /b/ "));
    }

    [Fact]
    public void ImagePrefersMediaThumbnailThenEnclosureThenFirstImg()
    {
        static System.ServiceModel.Syndication.SyndicationItem Item(string xml)
        {
            var feed = Fetcher.Parse(new MemoryStream(Encoding.UTF8.GetBytes(
                $"""<rss version="2.0" xmlns:media="http://search.yahoo.com/mrss/"><channel><title>t</title>{xml}</channel></rss>""")));
            return feed.Items.Single();
        }
        var yt = Item("""<item><title>v</title><media:group><media:thumbnail url="https://i.ytimg.com/vi/x/hq.jpg" /></media:group></item>""");
        Assert.Equal("https://i.ytimg.com/vi/x/hq.jpg", Fetcher.Image(yt, ""));
        var enc = Item("""<item><title>e</title><enclosure url="https://e.example/p.png" type="image/png" length="1" /></item>""");
        Assert.Equal("https://e.example/p.png", Fetcher.Image(enc, ""));
        var html = Item("<item><title>h</title></item>");
        Assert.Equal("https://h.example/a.jpg?x=1&y=2", Fetcher.Image(html, """<p><img alt="" src="https://h.example/a.jpg?x=1&amp;y=2"></p>"""));
        Assert.Equal("", Fetcher.Image(html, """<img src="/relative.jpg">"""));
    }
}
