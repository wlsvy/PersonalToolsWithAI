// Custom feeds: article list pages without RSS, turned into a SyndicationFeed so the normal entry pipeline stores them.
// The body is fetched later by Fetcher.Article like any thin feed entry.
using System.Globalization;
using System.ServiceModel.Syndication;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace RssServer;

public static class HtmlList
{
    sealed record Site(string Host, string[] PathPrefixes, string Item, string Link, string Date);

    // ponytail: one CSS-selector rule per site; a site whose list isn't in the served HTML (JS-rendered) needs a real parser.
    static readonly Site[] Sites =
    [
        // hankyung.com list pages, e.g. /premium9/0102001, /mr: <div class="news-item"> <h2 class="news-tit"><a href> … <span class="date">
        new("www.hankyung.com", ["/premium9/", "/mr"], ".news-item", ".news-tit a", ".date"),
    ];

    static readonly TimeSpan Kst = TimeSpan.FromHours(9);

    static Site? Find(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u)
            ? Sites.FirstOrDefault(s => u.Host == s.Host && s.PathPrefixes.Any(p => u.AbsolutePath.StartsWith(p, StringComparison.Ordinal)))
            : null;

    public static bool Handles(string url) => Find(url) != null;

    /// Items in page order; links resolved against the page and de-duplicated; dates read as KST ("yyyy.MM.dd HH:mm" or "yyyy.MM.dd").
    public static SyndicationFeed Parse(string url, Stream html)
    {
        var site = Find(url) ?? throw new InvalidOperationException($"no list rule for {url}");
        var doc = new HtmlParser().ParseDocument(html);
        var page = new Uri(url);
        var feed = new SyndicationFeed { Title = new TextSyndicationContent(doc.Title?.Trim() ?? page.Host) };
        feed.Links.Add(SyndicationLink.CreateAlternateLink(page));
        var seen = new HashSet<string>();
        var items = new List<SyndicationItem>();
        foreach (var el in doc.QuerySelectorAll(site.Item))
        {
            if (el.QuerySelector(site.Link) is not { } a || a.GetAttribute("href") is not { } href) continue;
            if (!Uri.TryCreate(page, href, out var link) || link.Scheme is not ("http" or "https") || !seen.Add(link.AbsoluteUri)) continue;
            var title = a.TextContent.Trim();
            if (title == "") continue;
            var item = new SyndicationItem { Id = link.AbsoluteUri, Title = new TextSyndicationContent(title) };
            item.Links.Add(SyndicationLink.CreateAlternateLink(link));
            if (Date(el.QuerySelector(site.Date)) is { } d) item.PublishDate = d;
            items.Add(item);
        }
        if (items.Count == 0) throw new FormatException("no articles found on the list page (layout changed?)");
        feed.Items = items;
        return feed;
    }

    static DateTimeOffset? Date(IElement? el)
    {
        var s = el?.TextContent.Trim() ?? "";
        foreach (var f in new[] { "yyyy.MM.dd HH:mm", "yyyy.MM.dd" })
            if (DateTime.TryParseExact(s, f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return new DateTimeOffset(d, Kst);
        return null; // e.g. "수시": Fetcher falls back to fetch time
    }
}
