using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using static RssServer.Tests.Helpers;

namespace RssServer.Tests;

public class FetcherTests
{
    const string Rss = """
        <?xml version="1.0"?>
        <rss version="2.0" xmlns:dc="http://purl.org/dc/elements/1.1/"><channel><title>Test Feed</title><link>https://example.com</link>
        <item><guid>g1</guid><title>One</title><link>javascript:alert(1)</link>
        <description><![CDATA[<p>hi</p><script>alert(1)</script>]]></description>
        <pubDate>Mon, 02 Nov 2026 10:00:00 GMT</pubDate></item>
        <item><title>No guid</title><link>https://example.com/2</link><dc:creator>Kim</dc:creator><pubDate>not a date</pubDate></item>
        <item><title>No guid or link</title><pubDate>Mon, 02 Nov 2026 19:00:00 +0900</pubDate></item>
        </channel></rss>
        """;

    [Fact]
    public async Task RefreshRdf()
    {
        var (srv, url) = await FeedServer(ctx => ctx.Response.WriteAsync("""
            <?xml version="1.0" encoding="UTF-8"?>
            <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#" xmlns:dc="http://purl.org/dc/elements/1.1/"
                xmlns:enc="http://purl.oclc.org/net/rss_2.0/enc/" xmlns="http://purl.org/rss/1.0/">
            <channel rdf:about="https://example.com"><title>News</title><link>https://example.com</link></channel>
            <item rdf:about="https://example.com/doi/1"><title><![CDATA[One]]></title><link>https://example.com/1</link>
            <description><![CDATA[Body]]></description>
            <enc:enclosure rdf:resource="https://example.com/1.jpg" enc:length="165061" enc:type="image/jpeg" />
            <dc:date>2026-12-30
            T03:15:00
            Z</dc:date><dc:creator>Kim</dc:creator></item>
            </rdf:RDF>
            """));
        await using var _ = srv;
        using var tmp = new TempDir();
        var st = new SqliteStore(tmp.File("f.db"));
        var got = await NewFetcher(st, Cfg(new() { ["RSS_ALLOW_PRIVATE_FETCH"] = "1" })).Refresh(st.AddFeed(url, "").Id, TestContext.Current.CancellationToken);
        Assert.Equal(("", "News"), (got.Error, got.Title));
        var e = st.GetEntry(Assert.Single(st.ListEntries(new EntryFilter(null, false, false, 10, null))).Id);
        Assert.Equal(("https://example.com/doi/1", "https://example.com/1", "One", "Kim", "Body", "https://example.com/1.jpg"),
            (e.Guid, e.Url, e.Title, e.Author, e.Content, e.Image));
        Assert.Equal(DateTimeOffset.Parse("2026-12-30T03:15:00Z").ToUnixTimeSeconds(), e.Published);
    }

    static Fetcher NewFetcher(IStore st, Config cfg) => new(st, cfg, NullLogger<Fetcher>.Instance);

    static async Task<(Microsoft.AspNetCore.Builder.WebApplication, string, Func<int>)> Server()
    {
        var hits = 0;
        var (app, url) = await FeedServer(async ctx =>
        {
            Interlocked.Increment(ref hits);
            if (ctx.Request.Headers.IfNoneMatch == "\"v1\"")
            {
                ctx.Response.StatusCode = 304;
                return;
            }
            ctx.Response.Headers.ETag = "\"v1\"";
            await ctx.Response.WriteAsync(Rss);
        });
        return (app, url, () => hits);
    }

    [Fact]
    public async Task Refresh()
    {
        var ct = TestContext.Current.CancellationToken;
        using var tmp = new TempDir();
        var (srv, url, hits) = await Server();
        await using var _ = srv;
        var st = new SqliteStore(tmp.File("f.db"));
        var f = NewFetcher(st, Cfg(new() { ["RSS_ALLOW_PRIVATE_FETCH"] = "1" }));
        var fd = st.AddFeed(url, "");

        var got = await f.Refresh(fd.Id, ct);
        Assert.Equal("Test Feed", got.Title);
        Assert.Equal("https://example.com/", new Uri(got.SiteUrl).ToString());
        Assert.Equal("", got.Error);
        Assert.Equal(3, got.Unread);

        foreach (var e in st.ListEntries(new EntryFilter(null, false, false, 10, null)))
        {
            var full = st.GetEntry(e.Id);
            Assert.DoesNotContain("<script", full.Content);
            switch (full.Title)
            {
                case "One":
                    Assert.Equal("", full.Url); // non-http link dropped
                    Assert.Contains("<p>hi</p>", full.Content);
                    Assert.Equal(DateTimeOffset.Parse("2026-11-02T10:00:00Z").ToUnixTimeSeconds(), full.Published);
                    break;
                case "No guid":
                    Assert.Equal("https://example.com/2", full.Guid);
                    Assert.Equal("Kim", full.Author);
                    break;
                case "No guid or link":
                    Assert.StartsWith("sha256:", full.Guid);
                    Assert.Equal(DateTimeOffset.Parse("2026-11-02T10:00:00Z").ToUnixTimeSeconds(), full.Published);
                    break;
            }
        }

        // Second refresh sends the ETag, gets 304, and keeps entries.
        got = await f.Refresh(fd.Id, ct);
        Assert.Equal("", got.Error);
        Assert.Equal(3, got.Unread);
        Assert.Equal(2, hits());
    }

    [Fact]
    public async Task AtomFeed()
    {
        const string atom = """
            <?xml version="1.0" encoding="utf-8"?>
            <feed xmlns="http://www.w3.org/2005/Atom"><title>A</title><link href="https://a.example/"/><id>urn:a</id>
            <updated>2026-11-03T00:00:00Z</updated>
            <entry><id>urn:a:1</id><title>E</title><link href="https://a.example/1"/><updated>2026-11-03T00:00:00Z</updated>
            <author><name>Lee</name></author><content type="html">&lt;b&gt;x&lt;/b&gt;</content></entry></feed>
            """;
        using var tmp = new TempDir();
        var (app, url) = await FeedServer(ctx => ctx.Response.WriteAsync(atom));
        await using var _ = app;
        var st = new SqliteStore(tmp.File("a.db"));
        var fd = st.AddFeed(url, "");
        var got = await NewFetcher(st, Cfg(new() { ["RSS_ALLOW_PRIVATE_FETCH"] = "1" })).Refresh(fd.Id, TestContext.Current.CancellationToken);
        Assert.Equal("", got.Error);
        var e = st.GetEntry(st.ListEntries(new EntryFilter(null, false, false, 10, null))[0].Id);
        Assert.Equal(("urn:a:1", "https://a.example/1", "Lee", "<b>x</b>"), (e.Guid, e.Url, e.Author, e.Content));
    }

    [Fact]
    public async Task RefreshRecordsFetchError()
    {
        using var tmp = new TempDir();
        var st = new SqliteStore(tmp.File("e.db"));
        var fd = st.AddFeed("http://127.0.0.1:1/nope", "");
        var got = await NewFetcher(st, Cfg(new() { ["RSS_ALLOW_PRIVATE_FETCH"] = "1" })).Refresh(fd.Id, TestContext.Current.CancellationToken);
        Assert.NotEqual("", got.Error);
    }

    [Fact]
    public async Task PrivateAddressBlockedByDefault()
    {
        using var tmp = new TempDir();
        var (srv, url, hits) = await Server();
        await using var _ = srv;
        var st = new SqliteStore(tmp.File("p.db"));
        var fd = st.AddFeed(url, "");
        var got = await NewFetcher(st, Cfg()).Refresh(fd.Id, TestContext.Current.CancellationToken);
        Assert.Contains("RSS_ALLOW_PRIVATE_FETCH", got.Error);
        Assert.Equal(0, hits());
    }

    [Theory]
    [InlineData("127.0.0.1", false), InlineData("10.1.2.3", false), InlineData("192.168.0.1", false), InlineData("169.254.169.254", false)]
    [InlineData("100.100.1.1", false), InlineData("0.1.2.3", false), InlineData("198.18.0.1", false), InlineData("240.0.0.1", false)]
    [InlineData("255.255.255.255", false), InlineData("224.0.0.1", false), InlineData("172.16.0.1", false)]
    [InlineData("::1", false), InlineData("::ffff:127.0.0.1", false), InlineData("fe80::1", false), InlineData("fc00::1", false)]
    [InlineData("::127.0.0.1", false), InlineData("64:ff9b::7f00:1", false), InlineData("64:ff9b::a9fe:a9fe", false)]
    [InlineData("2002:7f00:1::", false), InlineData("2001::1", false), InlineData("ff02::1", false), InlineData("::", false)]
    [InlineData("8.8.8.8", true), InlineData("2606:4700::1111", true), InlineData("64:ff9b::808:808", true), InlineData("2002:808:808::", true)]
    public void IsPublic(string addr, bool want) => Assert.Equal(want, FeedClient.IsPublic(IPAddress.Parse(addr)));
}
