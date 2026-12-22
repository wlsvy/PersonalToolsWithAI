// Custom feeds: article list pages without RSS, turned into a SyndicationFeed so the normal entry pipeline stores them.
// The body is fetched later by Fetcher.Article like any thin feed entry.
using System.Globalization;
using System.ServiceModel.Syndication;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace RssServer;

public static class HtmlList
{
    // FeedTitle: selector whose text names the feed, for fragments without a <title>.
    // Title: selector inside the link for the headline, when the link also wraps a summary and date.
    sealed record Site(string Host, string[] PathPrefixes, string Item, string Link, string Date, string? FeedTitle = null, string? Title = null);

    // ponytail: one CSS-selector rule per site; a site whose list isn't in the served HTML (JS-rendered) needs a real parser.
    static readonly Site[] Sites =
    [
        // hankyung.com list pages, e.g. /premium9/0102001, /mr: <div class="news-item"> <h2 class="news-tit"><a href> … <span class="date">
        new("www.hankyung.com", ["/premium9/", "/mr"], ".news-item", ".news-tit a", ".date"),
        // DART disclosure search for one company, for unlisted ones whose companyRSS.xml says RSS isn't offered:
        // /dsab007/detailSearch.ax?textCrpCik=<8-digit corp code>&maxResults=30 → <tr> cells: no, company, report link, presenter, date
        new("dart.fss.or.kr", ["/dsab007/detailSearch.ax"], "tr", "a[href^='/dsaf001/']", "td:nth-child(5)", "td:nth-child(2) a"),
        // MTN reporter pages, e.g. /reporter/서정근: <li><a href="/article/…"> <h2>title</h2> <p>summary</p> <time>yyyy-MM-dd HH:mm:ss
        new("news.mtn.co.kr", ["/reporter/"], "li", "a[href^='/article/']", "time", Title: "h2"),
        // korea.kr policy news (no RSS offered), e.g. /news/policyNewsList.do?smenu=EDS01:
        // <div class="list_type"><li><a href="/news/policyNewsView.do?newsId=…"> <strong>title</strong> … <span class="source"><span>yyyy-MM-dd</span>
        // (.list_type skips the undated "많이 본 뉴스" sidebar links that carry &pWise=…)
        new("www.korea.kr", ["/news/policyNewsList.do"], ".list_type li", "a[href*='policyNewsView.do']", ".source span:first-child", Title: "strong"),
    ];

    static readonly TimeSpan Kst = TimeSpan.FromHours(9);

    static Site? Find(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u)
            ? Sites.FirstOrDefault(s => u.Host == s.Host && s.PathPrefixes.Any(p => u.AbsolutePath.StartsWith(p, StringComparison.Ordinal)))
            : null;

    public static bool Handles(string url) =>
        Find(url) != null || (Uri.TryCreate(url, UriKind.Absolute, out var u) && IsKasiEvents(u));

    // KASI monthly sky events (https://astro.kasi.re.kr/kor/life/pageView/7): a calendar table with no per-event links,
    // so each event line becomes its own entry, keyed by date + text and dated (KST) from the "yyyy년 M월" heading,
    // the day cell and the event's trailing HH:mm. The page shows the current month, so next month's events appear on the 1st.
    static bool IsKasiEvents(Uri u) => u.Host == "astro.kasi.re.kr" && u.AbsolutePath == "/kor/life/pageView/7";

    static SyndicationFeed KasiEvents(Uri page, Stream html)
    {
        var doc = new HtmlParser().ParseDocument(html);
        var ym = Regex.Match(doc.QuerySelector(".ephemeris_top_tit")?.TextContent ?? "", @"(\d{4})년\s*(\d{1,2})월");
        if (!ym.Success) throw new FormatException("no month heading on the sky events page (layout changed?)");
        var (year, month) = (int.Parse(ym.Groups[1].Value), int.Parse(ym.Groups[2].Value));
        var feed = new SyndicationFeed { Title = new TextSyndicationContent("월별천문현상 | 한국천문연구원") };
        feed.Links.Add(SyndicationLink.CreateAlternateLink(page));
        var items = new List<SyndicationItem>();
        foreach (var row in doc.QuerySelectorAll(".ephemeris_table_list tbody tr"))
        {
            var d = Regex.Match(row.QuerySelector(".day strong")?.TextContent ?? "", @"\d+");
            if (!d.Success) continue;
            foreach (var li in row.QuerySelectorAll(".notice li"))
            {
                var text = string.Join(' ', li.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                if (text == "") continue;
                var t = Regex.Match(text, @"(\d{2}):(\d{2})$");
                var when = new DateTimeOffset(year, month, int.Parse(d.Value),
                    t.Success ? int.Parse(t.Groups[1].Value) : 0, t.Success ? int.Parse(t.Groups[2].Value) : 0, 0, Kst);
                var item = new SyndicationItem
                {
                    Id = $"{page.AbsoluteUri}#{when:yyyy-MM-dd} {text}",
                    Title = new TextSyndicationContent($"{month}/{when.Day} {text}"),
                    PublishDate = when,
                };
                item.Links.Add(SyndicationLink.CreateAlternateLink(page));
                items.Add(item);
            }
        }
        if (items.Count == 0) throw new FormatException("no events found on the sky events page (layout changed?)");
        feed.Items = items;
        return feed;
    }

    /// Items in page order; links resolved against the page and de-duplicated; dates read as KST ("yyyy.MM.dd HH:mm", "yyyy.MM.dd", "yyyy-MM-dd HH:mm:ss" or "yyyy-MM-dd").
    public static SyndicationFeed Parse(string url, Stream html)
    {
        var page = new Uri(url);
        if (IsKasiEvents(page)) return KasiEvents(page, html);
        var site = Find(url) ?? throw new InvalidOperationException($"no list rule for {url}");
        var doc = new HtmlParser().ParseDocument(html);
        var name = site.FeedTitle is { } t ? doc.QuerySelector(t)?.TextContent.Trim() : doc.Title?.Trim();
        var feed = new SyndicationFeed { Title = new TextSyndicationContent(string.IsNullOrEmpty(name) ? page.Host : name) };
        feed.Links.Add(SyndicationLink.CreateAlternateLink(page));
        var seen = new HashSet<string>();
        var items = new List<SyndicationItem>();
        foreach (var el in doc.QuerySelectorAll(site.Item))
        {
            if (el.QuerySelector(site.Link) is not { } a || a.GetAttribute("href") is not { } href) continue;
            if (!Uri.TryCreate(page, href, out var link) || link.Scheme is not ("http" or "https") || !seen.Add(link.AbsoluteUri)) continue;
            var title = string.Join(' ', ((site.Title is { } ts ? a.QuerySelector(ts) : null) ?? a).TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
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
        foreach (var f in new[] { "yyyy.MM.dd HH:mm", "yyyy.MM.dd", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd" })
            if (DateTime.TryParseExact(s, f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                return new DateTimeOffset(d, Kst);
        return null; // e.g. "수시": Fetcher falls back to fetch time
    }
}
