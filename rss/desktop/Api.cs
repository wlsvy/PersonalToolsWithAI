// API v1 client (contract: rss/docs/api.ai.md). Only this file knows paths.
using System.ComponentModel;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RssDesktop;

public sealed record Feed(long Id, string Url, string Title, string SiteUrl, string Category, long LastFetched, string Error, int Unread);

public sealed record EntryDto(long Id, long FeedId, string Url, string Title, string Author, long Published, bool Read, bool Starred, string? Content);

public sealed record Page(List<EntryDto> Entries, string? Next);

public sealed class ApiException(string message) : Exception(message);

public sealed class ApiClient
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    readonly HttpClient _http;

    public ApiClient(string serverUrl, string token)
    {
        _http = new HttpClient { BaseAddress = new Uri(serverUrl.TrimEnd('/') + "/api/v1/"), Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    async Task<HttpResponseMessage> Send(HttpMethod method, string path, object? body = null)
    {
        using var req = new HttpRequestMessage(method, path);
        if (body != null) req.Content = JsonContent.Create(body, options: Json);
        var resp = await _http.SendAsync(req);
        if (resp.IsSuccessStatusCode) return resp;
        string? msg = null;
        try { msg = (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString(); }
        catch (Exception) { }
        throw new ApiException($"{(int)resp.StatusCode} {msg ?? resp.ReasonPhrase}");
    }

    async Task<T> Get<T>(HttpMethod method, string path, object? body = null)
    {
        using var resp = await Send(method, path, body);
        return (await resp.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public Task<List<Feed>> Feeds() => Get<List<Feed>>(HttpMethod.Get, "feeds");
    public Task<Feed> AddFeed(string url) => Get<Feed>(HttpMethod.Post, "feeds", new { url });
    public Task<Feed> RefreshFeed(long id) => Get<Feed>(HttpMethod.Post, $"feeds/{id}/refresh");
    public Task<EntryDto> Entry(long id) => Get<EntryDto>(HttpMethod.Get, $"entries/{id}");

    public Task<Page> Entries(long? feed, bool unread, string? before)
    {
        var q = new List<string>();
        if (feed != null) q.Add($"feed={feed}");
        if (unread) q.Add("unread=1");
        if (before != null) q.Add("before=" + Uri.EscapeDataString(before));
        return Get<Page>(HttpMethod.Get, "entries" + (q.Count > 0 ? "?" + string.Join("&", q) : ""));
    }

    public async Task Patch(long id, bool? read = null, bool? starred = null) =>
        (await Send(HttpMethod.Patch, $"entries/{id}", new { read, starred })).Dispose();

    public async Task ReadAll(long? feed) =>
        (await Send(HttpMethod.Post, "entries/read-all" + (feed != null ? $"?feed={feed}" : ""))).Dispose();
}

/// List row for an entry; Read/Starred change in place when toggled.
public sealed class EntryItem(EntryDto dto, string feedTitle) : INotifyPropertyChanged
{
    public EntryDto Dto { get; } = dto;
    public string Title => Dto.Title == "" ? "(제목 없음)" : Dto.Title;
    public string Meta => $"{feedTitle} · {DateTimeOffset.FromUnixTimeSeconds(Dto.Published).ToLocalTime():yyyy-MM-dd HH:mm}";

    bool _read = dto.Read;
    public bool Read { get => _read; set { _read = value; Changed(); Changed(nameof(Weight)); } }

    bool _starred = dto.Starred;
    public bool Starred { get => _starred; set { _starred = value; Changed(); } }

    public Avalonia.Media.FontWeight Weight => Read ? Avalonia.Media.FontWeight.Normal : Avalonia.Media.FontWeight.SemiBold;
    public string FeedTitle => feedTitle;

    public event PropertyChangedEventHandler? PropertyChanged;
    void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed record FeedItem(long? Id, string Title, int Unread, string Error)
{
    public bool HasUnread => Unread > 0;
    public bool HasError => Error != "";
    public Avalonia.Media.FontWeight Weight => HasUnread ? Avalonia.Media.FontWeight.SemiBold : Avalonia.Media.FontWeight.Normal;
}

public static partial class Html
{
    [GeneratedRegex(@"<\s*br\s*/?>|</\s*(p|div|li|h[1-6]|tr|blockquote|pre)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex Breaks();

    [GeneratedRegex(@"<li[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ListItem();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex BlankLines();

    // ponytail: plain-text rendering (no images, links or tables); swap in an HTML control if reading needs it.
    public static string ToText(string html)
    {
        var s = Breaks().Replace(html, "\n");
        s = ListItem().Replace(s, "• ");
        s = WebUtility.HtmlDecode(Tags().Replace(s, ""));
        return BlankLines().Replace(s.Replace("\r", ""), "\n\n").Trim();
    }
}
