// Fetches, parses and sanitizes feeds, then stores them.
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.ServiceModel.Syndication;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Ganss.Xss;

namespace RssServer;

public sealed class Fetcher(IStore store, Config cfg, ILogger<Fetcher> log) : BackgroundService
{
    readonly HttpClient _http = FeedClient.Create(cfg);
    readonly HtmlSanitizer _sanitizer = new();

    /// Refreshes all feeds now and then every interval until shutdown.
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(cfg.Interval);
        try
        {
            do await RefreshAll(ct);
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    /// Refreshes every feed with bounded concurrency.
    public async Task RefreshAll(CancellationToken ct)
    {
        List<Feed> feeds;
        try { feeds = store.ListFeeds(); }
        catch (Exception e) { log.LogError(e, "list feeds"); return; }

        await Parallel.ForEachAsync(feeds, new ParallelOptions { MaxDegreeOfParallelism = cfg.FetchConcurrency, CancellationToken = ct },
            async (fd, ct) =>
            {
                try { await Refresh(fd.Id, ct); }
                catch (Exception e) when (!ct.IsCancellationRequested) { log.LogError(e, "refresh feed {Id}", fd.Id); }
            });
    }

    /// Fetches one feed. Fetch/parse failures are recorded on the feed's error field; only storage errors are thrown.
    public async Task<Feed> Refresh(long id, CancellationToken ct)
    {
        var fd = store.GetFeed(id);
        var meta = new FeedMeta(fd.Title, fd.SiteUrl, fd.ETag, fd.LastModified, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), "");
        List<Entry>? entries = null;
        try
        {
            (entries, meta) = await Fetch(fd, meta, ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            meta = meta with { Error = e.GetBaseException().Message };
            log.LogWarning("fetch feed {Url}: {Error}", fd.Url, meta.Error);
        }
        if (entries is { Count: > 0 }) store.UpsertEntries(id, entries);
        store.UpdateFeedMeta(id, meta);
        return store.GetFeed(id);
    }

    /// Returns parsed entries and updated meta; null entries on 304.
    async Task<(List<Entry>?, FeedMeta)> Fetch(Feed fd, FeedMeta meta, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, fd.Url);
        if (fd.ETag != "") req.Headers.TryAddWithoutValidation("If-None-Match", fd.ETag);
        if (fd.LastModified != "") req.Headers.TryAddWithoutValidation("If-Modified-Since", fd.LastModified);
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (resp.StatusCode == HttpStatusCode.NotModified) return (null, meta);
        if (resp.StatusCode != HttpStatusCode.OK) throw new HttpRequestException($"http status {(int)resp.StatusCode}");

        var body = await ReadLimited(resp, ct);
        var parsed = HtmlList.Handles(fd.Url) ? HtmlList.Parse(fd.Url, body) : Parse(body);

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        meta = meta with
        {
            Title = parsed.Title?.Text ?? "",
            SiteUrl = FeedClient.WebUrl(AlternateLink(parsed.Links)),
            ETag = resp.Headers.ETag?.ToString() ?? "",
            LastModified = resp.Content.Headers.TryGetValues("Last-Modified", out var lm) ? lm.First() : "",
        };
        return ([.. parsed.Items.Select(it => ToEntry(it, now))], meta);
    }

    /// Response body, capped at RSS_MAX_FEED_BYTES.
    async Task<MemoryStream> ReadLimited(HttpResponseMessage resp, CancellationToken ct)
    {
        var body = new MemoryStream();
        await using (var s = await resp.Content.ReadAsStreamAsync(ct))
        {
            var buf = new byte[81920];
            int n;
            while ((n = await s.ReadAsync(buf, ct)) > 0)
            {
                body.Write(buf, 0, n);
                if (body.Length > cfg.MaxFeedBytes) throw new InvalidDataException("response exceeds size limit");
            }
        }
        body.Position = 0;
        return body;
    }

    /// The entry's own page, reduced to its main content and sanitized; fetched once, then served from the DB.
    /// Uses the same SSRF-guarded client as feeds. Throws HttpRequestException / InvalidDataException on fetch problems.
    public async Task<string> Article(long id, CancellationToken ct)
    {
        var cached = store.GetArticle(id);
        if (cached != "") return cached;
        var url = store.GetEntry(id).Url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https"))
            throw new InvalidDataException("entry has no http(s) link");
        using var resp = await _http.GetAsync(u, HttpCompletionOption.ResponseHeadersRead, ct);
        if (resp.StatusCode != HttpStatusCode.OK) throw new HttpRequestException($"http status {(int)resp.StatusCode}");
        if (resp.Content.Headers.ContentType?.MediaType is not ("text/html" or "application/xhtml+xml"))
            throw new InvalidDataException($"not an HTML page ({resp.Content.Headers.ContentType?.MediaType})");
        var html = _sanitizer.Sanitize(RssServer.Article.Extract(await ReadLimited(resp, ct)));
        if (html != "") store.SetArticle(id, html);
        return html;
    }

    static readonly XmlReaderSettings XmlSettings = new() { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };

    /// RSS 2.0 or Atom 1.0. Dates and links are parsed leniently so one bad value doesn't fail the whole feed.
    public static SyndicationFeed Parse(Stream body)
    {
        using var xr = XmlReader.Create(body, XmlSettings);
        foreach (SyndicationFeedFormatter f in new SyndicationFeedFormatter[] { new Rss20FeedFormatter(), new Atom10FeedFormatter() })
        {
            if (!f.CanRead(xr)) continue;
            f.DateTimeParser = LenientDate;
            f.UriParser = LenientUri;
            f.ReadFrom(xr);
            return f.Feed;
        }
        throw new FormatException("unsupported feed format (want RSS 2.0 or Atom)");
    }

    static readonly Regex NumericZone = new(@"\s([+-]\d{2})(\d{2})$");

    // Unparseable dates become MinValue and fall back like missing ones.
    static bool LenientDate(XmlDateTimeData data, out DateTimeOffset value)
    {
        var s = data.DateTimeString.Trim();
        if (!DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out value) &&
            !DateTimeOffset.TryParse(NumericZone.Replace(s, " $1:$2"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out value))
        {
            value = DateTimeOffset.MinValue;
        }
        return true;
    }

    static bool LenientUri(XmlUriData data, out Uri? uri)
    {
        if (!Uri.TryCreate(data.UriString.Trim(), data.UriKind, out uri)) uri = new Uri("", UriKind.Relative);
        return true;
    }

    static string? AlternateLink(IEnumerable<SyndicationLink> links) =>
        links.FirstOrDefault(l => l.RelationshipType is null or "alternate")?.Uri?.OriginalString;

    const string ContentNs = "http://purl.org/rss/1.0/modules/content/";
    const string DcNs = "http://purl.org/dc/elements/1.1/";

    Entry ToEntry(SyndicationItem it, long now)
    {
        var published = it.PublishDate != DateTimeOffset.MinValue ? it.PublishDate.ToUnixTimeSeconds()
            : it.LastUpdatedTime != DateTimeOffset.MinValue ? it.LastUpdatedTime.ToUnixTimeSeconds()
            : now;
        var content = Extension(it, "encoded", ContentNs) ?? (it.Content as TextSyndicationContent)?.Text ?? it.Summary?.Text ?? "";
        var author = it.Authors.Select(a => a.Name).FirstOrDefault(n => !string.IsNullOrEmpty(n))
            ?? Extension(it, "creator", DcNs)
            ?? it.Authors.Select(a => a.Email).FirstOrDefault(e => !string.IsNullOrEmpty(e))
            ?? "";
        var link = AlternateLink(it.Links);
        var title = it.Title?.Text ?? "";
        return new Entry(0, 0, Guid(it.Id, link, title, published), FeedClient.WebUrl(link), title, author, published, false, false,
            _sanitizer.Sanitize(content), Image(it, content));
    }

    const string MediaNs = "http://search.yahoo.com/mrss/";
    static readonly Regex ImgSrc = new(@"<img\b[^>]*?\bsrc\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase);

    /// Representative image: media:thumbnail / image media:content (also inside media:group, as YouTube uses),
    /// then an image enclosure, then the first absolute <img> in the content. "" when none.
    public static string Image(SyndicationItem it, string html)
    {
        static bool Http(string? u) => FeedClient.WebUrl(u) != "";
        foreach (var ext in it.ElementExtensions.Where(e => e.OuterNamespace == MediaNs))
        {
            using var reader = ext.GetReader();
            var url = ((XElement)XNode.ReadFrom(reader)).DescendantsAndSelf()
                .Where(x => x.Name.Namespace == MediaNs && (x.Name.LocalName == "thumbnail" ||
                    x.Name.LocalName == "content" && ((string?)x.Attribute("medium") == "image" || ((string?)x.Attribute("type") ?? "").StartsWith("image/"))))
                .Select(x => (string?)x.Attribute("url")).FirstOrDefault(Http);
            if (url != null) return url;
        }
        var enclosure = it.Links.FirstOrDefault(l => l.RelationshipType == "enclosure" && (l.MediaType ?? "").StartsWith("image/"))?.Uri?.OriginalString;
        if (Http(enclosure)) return enclosure!;
        var m = ImgSrc.Match(html);
        var src = m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value) : null;
        return Http(src) ? src! : "";
    }

    static string? Extension(SyndicationItem it, string name, string ns) =>
        it.ElementExtensions.ReadElementExtensions<string>(name, ns).FirstOrDefault(v => !string.IsNullOrEmpty(v));

    /// Falls back to link, then a hash of title+published, so dedupe still works for feeds that omit GUIDs.
    internal static string Guid(string? id, string? link, string title, long published)
    {
        if (!string.IsNullOrEmpty(id)) return id;
        if (!string.IsNullOrEmpty(link)) return link;
        var sum = SHA256.HashData(Encoding.UTF8.GetBytes(title + "\0" + published.ToString(CultureInfo.InvariantCulture)));
        return "sha256:" + Convert.ToHexStringLower(sum);
    }
}
