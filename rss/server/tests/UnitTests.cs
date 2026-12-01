using static RssServer.Tests.Helpers;

namespace RssServer.Tests;

public class ConfigTests
{
    [Fact]
    public void Defaults()
    {
        var c = Cfg();
        Assert.Equal("127.0.0.1:8080", c.Addr);
        Assert.Equal(TimeSpan.FromMinutes(30), c.Interval);
        Assert.Equal(200, c.PageMax);
        Assert.False(c.AllowPrivateFetch);
    }

    [Theory]
    [InlineData("RSS_TOKEN", "")]
    [InlineData("RSS_INTERVAL", "soon")]
    [InlineData("RSS_INTERVAL", "-5m")]
    [InlineData("RSS_PAGE_MAX", "-1")]
    [InlineData("RSS_PAGE_DEFAULT", "300")]
    [InlineData("RSS_ALLOW_PRIVATE_FETCH", "maybe")]
    public void Invalid(string key, string value)
    {
        var env = new Dictionary<string, string> { ["RSS_TOKEN"] = "t", [key] = value };
        if (value == "") env.Remove(key);
        Assert.Throws<ConfigException>(() => Config.Load(k => env.GetValueOrDefault(k)));
    }

    [Theory]
    [InlineData("30m", 1800_000), InlineData("1h30m", 5400_000), InlineData("1.5s", 1500), InlineData("500ms", 500), InlineData("2h", 7200_000)]
    public void GoDurations(string s, long ms)
    {
        Assert.True(Config.TryParseDuration(s, out var d));
        Assert.Equal(TimeSpan.FromMilliseconds(ms), d);
    }

    [Theory]
    [InlineData("10"), InlineData("m"), InlineData("5 m"), InlineData("5x"), InlineData("")]
    public void BadDurations(string s) => Assert.False(Config.TryParseDuration(s, out _));
}

public class OpmlTests
{
    [Fact]
    public void RoundTrip()
    {
        OpmlItem[] input =
        [
            new("https://a.com/feed", "A", "https://a.com", "tech"),
            new("https://b.com/feed", "B"),
            new("https://c.com/feed", "C", "", "tech"),
        ];
        var buf = new MemoryStream();
        Opml.Write(buf, "rss", input);
        buf.Position = 0;
        // Write groups by category, so the order becomes: tech folder (A, C), then B.
        Assert.Equal([input[0], input[2], input[1]], Opml.Parse(buf));
    }

    [Fact]
    public void NestedCategoryKeepsFolderPath()
    {
        const string src = """
            <opml version="2.0"><body>
            <outline text="Outer"><outline text="Inner">
              <outline text="X" xmlUrl="https://x.com/feed"/>
            </outline></outline></body></opml>
            """;
        var items = Opml.Parse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(src)));
        Assert.Equal([new OpmlItem("https://x.com/feed", "X", "", "Outer/Inner")], items);
    }

    [Fact]
    public void RejectsDtd()
    {
        const string src = """<?xml version="1.0"?><!DOCTYPE x [<!ENTITY e "boom">]><opml version="2.0"><body/></opml>""";
        Assert.Throws<System.Xml.XmlException>(() => Opml.Parse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(src))));
    }
}

public class StoreTests
{
    [Fact]
    public void UpsertKeepsReadStateAndCascadeDeletes()
    {
        using var tmp = new TempDir();
        var st = new SqliteStore(tmp.File("s.db"));
        var fd = st.AddFeed("https://a.com/feed", "");
        Assert.Throws<DuplicateException>(() => st.AddFeed("https://a.com/feed", ""));
        Entry E(string title) => new(0, 0, "g", "", title, "", 100, false, false, "c");

        st.UpsertEntries(fd.Id, [E("old")]);
        var id = st.ListEntries(new EntryFilter(null, false, false, 10, null))[0].Id;
        st.UpdateEntry(id, true, null);
        st.UpsertEntries(fd.Id, [E("new")]);
        var e = st.GetEntry(id);
        Assert.Equal(("new", true, false), (e.Title, e.Read, e.Starred));
        st.UpdateEntry(id, null, true);
        Assert.Equal((true, true), (st.GetEntry(id).Read, st.GetEntry(id).Starred));

        // Reopening must not re-run migrations.
        _ = new SqliteStore(tmp.File("s.db"));

        st.DeleteFeed(fd.Id);
        Assert.Throws<NotFoundException>(() => st.GetEntry(id));
        Assert.Throws<NotFoundException>(() => st.DeleteFeed(fd.Id));
    }
}
