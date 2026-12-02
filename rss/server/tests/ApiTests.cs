using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using static RssServer.Tests.Helpers;

namespace RssServer.Tests;

public class ApiTests
{
    const string TestRss = """
        <?xml version="1.0"?><rss version="2.0"><channel><title>T</title>
        <item><guid>1</guid><title>One</title><pubDate>Mon, 02 Nov 2026 10:00:00 GMT</pubDate></item>
        <item><guid>2</guid><title>Two</title><pubDate>Tue, 03 Nov 2026 10:00:00 GMT</pubDate></item>
        </channel></rss>
        """;

    static HttpClient Client(string baseUrl, string? token)
    {
        var c = new HttpClient { BaseAddress = new Uri(baseUrl + Api.BasePath + "/") };
        if (token != null) c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    static async Task<(int, JsonElement)> Do(HttpClient c, string method, string path, string? body = null)
    {
        using var req = new HttpRequestMessage(new HttpMethod(method), path.TrimStart('/'));
        if (body != null) req.Content = new StringContent(body);
        using var resp = await c.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        return ((int)resp.StatusCode, text == "" ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    [Fact]
    public async Task ApiFlow()
    {
        using var tmp = new TempDir();
        var (feedApp, feedUrl) = await FeedServer(ctx => ctx.Response.WriteAsync(TestRss));
        await using var feedSrv = feedApp;
        var cfg = Cfg(new() { ["RSS_ALLOW_PRIVATE_FETCH"] = "1", ["RSS_DB"] = tmp.File("api.db"), ["RSS_ADDR"] = "127.0.0.1:0" });
        await using var app = Api.Build(cfg);
        var baseUrl = await Start(app);
        var c = Client(baseUrl, "secret");

        Assert.Equal(401, (await Do(Client(baseUrl, null), "GET", "/feeds")).Item1);
        Assert.Equal(401, (await Do(Client(baseUrl, "wrong"), "GET", "/feeds")).Item1);
        Assert.Equal(404, (await Do(c, "GET", "/nope")).Item1);

        var (code, fd) = await Do(c, "POST", "/feeds", $$"""{"url":"{{feedUrl}}"}""");
        Assert.Equal(201, code);
        Assert.Equal(2, fd.GetProperty("unread").GetInt32());
        Assert.False(fd.TryGetProperty("eTag", out _));
        Assert.Equal(409, (await Do(c, "POST", "/feeds", $$"""{"url":"{{feedUrl}}"}""")).Item1);
        Assert.Equal(400, (await Do(c, "POST", "/feeds", """{"url":"file:///etc/passwd"}""")).Item1);
        Assert.Equal(400, (await Do(c, "POST", "/feeds", "not json")).Item1);

        var (_, p1) = await Do(c, "GET", "/entries?limit=1");
        var e1 = p1.GetProperty("entries");
        Assert.Equal(1, e1.GetArrayLength());
        Assert.Equal("Two", e1[0].GetProperty("title").GetString());
        Assert.False(e1[0].TryGetProperty("content", out _));
        var next = p1.GetProperty("next").GetString()!;

        var (_, p2) = await Do(c, "GET", "/entries?limit=1&before=" + next);
        Assert.Equal("One", p2.GetProperty("entries")[0].GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, p2.GetProperty("next").ValueKind);
        // Oldest first; the cursor keeps going in that direction.
        var (_, a1) = await Do(c, "GET", "/entries?limit=1&order=asc");
        Assert.Equal("One", a1.GetProperty("entries")[0].GetProperty("title").GetString());
        var (_, a2) = await Do(c, "GET", "/entries?limit=1&order=asc&before=" + a1.GetProperty("next").GetString());
        Assert.Equal("Two", a2.GetProperty("entries")[0].GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, a2.GetProperty("next").ValueKind);
        Assert.Equal(400, (await Do(c, "GET", "/entries?order=up")).Item1);
        Assert.Equal(400, (await Do(c, "GET", "/entries?before=x")).Item1);
        Assert.Equal(400, (await Do(c, "GET", "/entries?limit=0")).Item1);

        var id = e1[0].GetProperty("id").GetInt64();
        var (_, full) = await Do(c, "GET", $"/entries/{id}");
        Assert.True(full.TryGetProperty("content", out _));
        Assert.Equal(204, (await Do(c, "PATCH", $"/entries/{id}", """{"read":true}""")).Item1);
        Assert.Equal(404, (await Do(c, "PATCH", "/entries/999999", """{"read":true}""")).Item1);
        Assert.Equal(400, (await Do(c, "PATCH", "/entries/abc", """{"read":true}""")).Item1);
        Assert.Equal(1, (await Do(c, "GET", "/unread")).Item2.GetProperty("total").GetInt32());

        Assert.Equal(204, (await Do(c, "POST", "/entries/read-all")).Item1);
        Assert.Equal(0, (await Do(c, "GET", "/unread")).Item2.GetProperty("total").GetInt32());

        // OPML: export, delete, re-import.
        var doc = await c.GetStringAsync("opml");
        Assert.Contains(feedUrl, doc);
        Assert.Equal(204, (await Do(c, "DELETE", $"/feeds/{fd.GetProperty("id").GetInt64()}")).Item1);
        var (impCode, imp) = await Do(c, "POST", "/opml", doc);
        Assert.Equal(200, impCode);
        Assert.Equal(1, imp.GetProperty("added").GetInt32());
        Assert.Equal(400, (await Do(c, "POST", "/opml", "<not-opml")).Item1);
    }

    [Fact]
    public async Task SpaFallback()
    {
        using var tmp = new TempDir();
        var web = Directory.CreateDirectory(tmp.File("web")).FullName;
        File.WriteAllText(Path.Combine(web, "index.html"), "INDEX");
        File.WriteAllText(Path.Combine(web, "app.js"), "JS");
        File.WriteAllText(Path.Combine(web, "manifest.webmanifest"), "{}");
        File.WriteAllText(tmp.File("secret"), "SECRET");
        var cfg = Cfg(new() { ["RSS_WEB_DIR"] = web, ["RSS_DB"] = tmp.File("spa.db"), ["RSS_ADDR"] = "127.0.0.1:0" });
        await using var app = Api.Build(cfg);
        var baseUrl = await Start(app);
        using var http = new HttpClient();

        foreach (var (path, want) in new[] { ("/", "INDEX"), ("/feeds/3", "INDEX"), ("/app.js", "JS"), ("/%2e%2e/secret", "INDEX") })
        {
            Assert.Equal(want, await http.GetStringAsync(baseUrl + path));
        }
        using var m = await http.GetAsync(baseUrl + "/manifest.webmanifest");
        Assert.Equal("application/manifest+json", m.Content.Headers.ContentType?.MediaType);
        // The API stays behind auth and never falls back to index.html.
        using var api = await http.GetAsync(baseUrl + "/api/v1/feeds");
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);
    }
}
