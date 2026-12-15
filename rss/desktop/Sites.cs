// Per-site reader overrides. Add a SiteOverride to Sites.All for another site.
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RssDesktop;

/// IgnoreFeedBody: the feed's own body is boilerplate (only the article is shown).
/// NoArticle: don't fetch the linked page for this entry. Comments: blocks (post, then one per comment) for a pane under the article.
public sealed record SiteOverride(string Name, Func<EntryDto, bool> Matches, bool IgnoreFeedBody = false,
    Func<EntryDto, bool>? NoArticle = null, Func<EntryDto, Task<List<string>>>? Comments = null);

public static partial class Sites
{
    public static readonly SiteOverride[] All =
    [
        // Hacker News: the feed body is only a "Comments" link. Article on top, the HN thread below.
        // Ask/Show HN posts link to HN itself; their text comes with the thread instead.
        new("Hacker News", e => HnItem(e) != null, IgnoreFeedBody: true,
            NoArticle: e => e.Url.Contains("news.ycombinator.com/item", StringComparison.Ordinal),
            Comments: e => HnThread(HnItem(e)!)),
    ];

    public static SiteOverride? For(EntryDto e) => All.FirstOrDefault(s => s.Matches(e));

    /// YouTube video entry: thumbnails are shown in black and white.
    public static bool IsYouTube(EntryDto e) =>
        Host(e.Url) is "youtube.com" or "www.youtube.com" or "m.youtube.com" or "youtu.be" || (Host(e.Image)?.EndsWith("ytimg.com") ?? false);

    static string? Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : null;

    [GeneratedRegex(@"news\.ycombinator\.com/item\?id=(\d+)")]
    private static partial Regex HnLink();

    static string? HnItem(EntryDto e) => HnLink().Match(e.Content ?? "") is { Success: true } m ? m.Groups[1].Value : null;

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    /// Post text (if any) plus the comment tree from the public Algolia HN API, as indented plain text — one block per
    /// comment, so the pane uses a text block each: one block for a 600-comment thread made drag-selecting lag.
    static async Task<List<string>> HnThread(string id)
    {
        var root = await Http.GetFromJsonAsync<JsonElement>($"https://hn.algolia.com/api/v1/items/{id}");
        var blocks = new List<string>();
        if (Str(root, "text") is { Length: > 0 } post) blocks.Add(Html.ToText(post) + "\n\n────────");
        var first = blocks.Count;
        Walk(root, 0);
        blocks.Insert(0, blocks.Count == first ? "(댓글 없음)" : $"댓글 {blocks.Count - first}개");
        return blocks;

        void Walk(JsonElement node, int depth)
        {
            if (!node.TryGetProperty("children", out var kids)) return;
            foreach (var c in kids.EnumerateArray())
            {
                if (Str(c, "text") is { Length: > 0 } text) // deleted comments have no text; their replies still show
                {
                    var pad = new string(' ', depth * 4);
                    var when = DateTimeOffset.TryParse(Str(c, "created_at"), out var t) ? t.ToLocalTime().ToString("MM-dd HH:mm") : "";
                    var sb = new StringBuilder().Append(pad).Append("▸ ").Append(Str(c, "author") ?? "?").Append(" · ").Append(when);
                    foreach (var line in Html.ToText(text).Split('\n')) sb.Append('\n').Append(pad).Append("  ").Append(line);
                    blocks.Add(sb.ToString());
                }
                Walk(c, depth + 1);
            }
        }
    }

    static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
