// Main content of an article page, for entries whose feed carries little or no body.
// Same steps as folo.nvim's article.lua: drop page chrome, then take the largest <article>, else <main>, else <body>.
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace RssServer;

public static class Article
{
    const string Chrome = "script, style, noscript, svg, iframe, nav, header, footer, aside, form";

    /// The chosen element's inner HTML (unsanitized). Charset comes from the page's meta tag or BOM.
    public static string Extract(Stream html)
    {
        var doc = new HtmlParser().ParseDocument(html);
        foreach (var el in doc.QuerySelectorAll(Chrome).ToList()) el.Remove();
        // itemprop=articleBody (schema.org) is the most precise marker when a site has it (e.g. hankyung.com).
        var main = doc.QuerySelector("[itemprop=articleBody]")
            ?? Largest(doc.QuerySelectorAll("article"))
            ?? Largest(doc.QuerySelectorAll("main"))
            ?? doc.Body;
        return main?.InnerHtml.Trim() ?? "";
    }

    static IElement? Largest(IHtmlCollection<IElement> els) => els.MaxBy(e => e.TextContent.Trim().Length);
}
