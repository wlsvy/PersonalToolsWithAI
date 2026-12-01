// Reads and writes OPML subscription lists.
using System.Xml;
using System.Xml.Linq;

namespace RssServer;

/// One feed subscription; Category is the folder path ("a/b" for nested folders).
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
                var name = (A("text") != "" ? A("text") : A("title")).Replace('/', '-').Trim();
                Walk(o.Elements("outline"), category == "" ? name : name == "" ? category : category + "/" + name);
            }
        }
    }

    /// Emits items grouped by category, in first-seen category order.
    public static void Write(Stream s, string title, IEnumerable<OpmlItem> items)
    {
        var body = new XElement("body");
        var folders = new Dictionary<string, XElement>();
        XElement Folder(string path)
        {
            if (folders.TryGetValue(path, out var f)) return f;
            var i = path.LastIndexOf('/');
            var name = path[(i + 1)..];
            f = new XElement("outline", new XAttribute("text", name), new XAttribute("title", name));
            (i < 0 ? body : Folder(path[..i])).Add(f);
            return folders[path] = f;
        }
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
            Folder(it.Category).Add(o);
        }
        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null),
            new XElement("opml", new XAttribute("version", "2.0"), new XElement("head", new XElement("title", title)), body));
        using var w = XmlWriter.Create(s, new XmlWriterSettings { Indent = true, NewLineChars = "\n", Async = false });
        doc.Save(w);
    }
}
