// Main content of an article page, for entries whose feed carries little or no body.
// Same steps as folo.nvim's article.lua: drop page chrome, then take the largest <article>, else <main>, else <body>.
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace RssServer;

public static class Article
{
    // ponytail: grow this list when a site's body comes out with page chrome; a per-site rule only if ids collide.
    const string BodyMarkers = "[itemprop=articleBody], #articletxt, #articleBody, #article-view-content-div, #dic_area";
    // A paywall widget on the page (hankyung.com 프리미엄: <div class="paywall …"> plus a <break> at the cut).
    const string Paywall = "[class~=paywall], break";
    public const string PaywallTop = "<p>🔒 유료 기사: 로그인하지 않으면 앞부분만 공개됩니다. 전문은 원문 링크(gx)에서 보세요.</p>";
    const string PaywallEnd = "<p>— 공개된 부분은 여기까지입니다 —</p>";
    const string Chrome = "script, style, noscript, svg, iframe, nav, header, footer, aside, form";

    /// The chosen element's inner HTML (unsanitized). Charset comes from the page's meta tag or BOM.
    public static string Extract(Stream html)
    {
        var doc = new HtmlParser().ParseDocument(html);
        var paywalled = doc.QuerySelector(Paywall) != null;
        foreach (var el in doc.QuerySelectorAll(Chrome).ToList()) el.Remove();
        // Precise body markers first: schema.org articleBody, then ids common on Korean news sites. Without them the
        // largest <article> may hold the headline, byline and share/login widgets too (hankyung.com: #articletxt).
        var main = doc.QuerySelector(BodyMarkers)
            ?? Largest(doc.QuerySelectorAll("article"))
            ?? Largest(doc.QuerySelectorAll("main"))
            ?? doc.Body;
        var body = main?.InnerHtml.Trim() ?? "";
        // Paywalled pages only serve a teaser; say so instead of letting it read as a complete article.
        return paywalled && body != "" ? PaywallTop + body + PaywallEnd : body;
    }

    static IElement? Largest(IHtmlCollection<IElement> els) => els.MaxBy(e => e.TextContent.Trim().Length);
}
