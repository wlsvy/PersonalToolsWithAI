// Reads and writes OPML subscription lists.
using System.Xml;
using System.Xml.Linq;

namespace RssServer;

/// One feed subscription; Category is the nearest enclosing folder.
public sealed record OpmlItem(string Url, string Title, string SiteUrl = "", string Category = "");

public static class Opml
{
    public static List<OpmlItem> Parse(Stream s)
    {
        // Default XmlReaderSettings prohibit DTDs, which blocks XXE / entity expansion.
        using var xr = XmlReader.Create(s);
        var doc = XDocument.Load(xr);
        if (doc.Root?.Name != "opml") throw new FormatException("root element is not <opml>");
        var items = new List<OpmlItem>();
        Walk(doc.Root.Element("body")?.Elements("outline") ?? [], "");
        return items;

        void Walk(IEnumerable<XElement> outlines, string category)
        {
            foreach (var o in outlines)
            {
                string A(string name) => (string?)o.Attribute(name) ?? "";
                if (A("xmlUrl") != "")
                {
                    items.Add(new OpmlItem(A("xmlUrl"), A("title") != "" ? A("title") : A("text"), A("htmlUrl"), category));
                    continue;
                }
                Walk(o.Elements("outline"), A("text") != "" ? A("text") : A("title"));
            }
        }
    }

    /// Emits items grouped by category, in first-seen category order.
    public static void Write(Stream s, string title, IEnumerable<OpmlItem> items)
    {
        var body = new XElement("body");
        var folders = new Dictionary<string, XElement>();
        foreach (var it in items)
        {
            var o = new XElement("outline",
                new XAttribute("text", it.Title),
                it.Title != "" ? new XAttribute("title", it.Title) : null,
                new XAttribute("type", "rss"),
                new XAttribute("xmlUrl", it.Url),
                it.SiteUrl != "" ? new XAttribute("htmlUrl", it.SiteUrl) : null);
            if (it.Category == "")
            {
                body.Add(o);
                continue;
            }
            if (!folders.TryGetValue(it.Category, out var folder))
            {
                folders[it.Category] = folder = new XElement("outline", new XAttribute("text", it.Category), new XAttribute("title", it.Category));
                body.Add(folder);
            }
            folder.Add(o);
        }
        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null),
            new XElement("opml", new XAttribute("version", "2.0"), new XElement("head", new XElement("title", title)), body));
        using var w = XmlWriter.Create(s, new XmlWriterSettings { Indent = true, NewLineChars = "\n", Async = false });
        doc.Save(w);
    }
}
