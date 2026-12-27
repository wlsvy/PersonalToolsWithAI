// API v1 client (contract: rss/docs/api.ai.md). Only this file knows paths.
using System.ComponentModel;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;

namespace RssDesktop;

/// Kind: "html" when the server builds the feed from an HTML list page; defaults to "rss" for servers that don't send it.
public sealed record Feed(long Id, string Url, string Title, string SiteUrl, string Category, long LastFetched, string Error, int Unread, string Kind = "rss");

public sealed record EntryDto(long Id, long FeedId, string Url, string Title, string Author, long Published, bool Read, bool Starred, string? Content, string Image = "");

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
    public async Task DeleteFeed(long id) => (await Send(HttpMethod.Delete, $"feeds/{id}")).Dispose();
    public Task<Feed> RefreshFeed(long id) => Get<Feed>(HttpMethod.Post, $"feeds/{id}/refresh");
    public Task<EntryDto> Entry(long id) => Get<EntryDto>(HttpMethod.Get, $"entries/{id}");
    /// Main content of the entry's own page (server fetches once and caches); throws ApiException (502) when it can't.
    public async Task<string> Article(long id) =>
        (await Get<JsonElement>(HttpMethod.Get, $"entries/{id}/article")).GetProperty("content").GetString() ?? "";

    public Task<Feed> SetCategory(long id, string category) => Get<Feed>(HttpMethod.Patch, $"feeds/{id}", new { category });

    public async Task RenameCategory(string from, string to) =>
        (await Send(HttpMethod.Post, "categories/rename", new { from, to })).Dispose();

    /// feed or category (folder incl. subfolders) narrows the list; neither = everything.
    public Task<Page> Entries(long? feed, string? category, IReadOnlyList<string>? exclude, bool unread, string? before, bool oldest = false, bool starred = false, int? limit = null)
    {
        var q = new List<string>();
        if (limit != null) q.Add($"limit={limit}");
        if (feed != null) q.Add($"feed={feed}");
        if (category != null) q.Add("category=" + Uri.EscapeDataString(category));
        foreach (var x in exclude ?? []) q.Add("exclude=" + Uri.EscapeDataString(x));
        if (unread) q.Add("unread=1");
        if (oldest) q.Add("order=asc");
        if (starred) q.Add("starred=1");
        if (before != null) q.Add("before=" + Uri.EscapeDataString(before));
        return Get<Page>(HttpMethod.Get, "entries" + (q.Count > 0 ? "?" + string.Join("&", q) : ""));
    }

    public async Task Patch(long id, bool? read = null, bool? starred = null) =>
        (await Send(HttpMethod.Patch, $"entries/{id}", new { read, starred })).Dispose();

    /// feed, else category, else everything minus the excluded folders.
    public async Task ReadAll(long? feed, string? category, IReadOnlyList<string>? exclude = null)
    {
        var q = feed != null ? $"?feed={feed}"
            : category != null ? "?category=" + Uri.EscapeDataString(category)
            : exclude is { Count: > 0 } ? "?" + string.Join("&", exclude.Select(x => "exclude=" + Uri.EscapeDataString(x)))
            : "";
        (await Send(HttpMethod.Post, "entries/read-all" + q)).Dispose();
    }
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

    Bitmap? _thumb;
    public Bitmap? Thumb { get => _thumb; private set { _thumb = value; Changed(); } }

    public bool HasImage => Dto.Image != "";

    Bitmap? _feedIcon;
    public Bitmap? FeedIcon { get => _feedIcon; private set { _feedIcon = value; Changed(); } }

    /// Starts downloading the representative image and the feed's favicon.
    public async void LoadImages(string iconUrl)
    {
        if (iconUrl != "") FeedIcon = await Thumbs.Get(iconUrl, 32);
        if (Dto.Image != "" && _thumb == null) Thumb = await Thumbs.Get(Dto.Image, gray: Sites.IsYouTube(Dto));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// Row of the feed management page.
public sealed record FeedRow(Feed Feed, string Title)
{
    public string Url => Feed.Url;
    public string Group => Feed.Category == "" ? "—" : Feed.Category;
    public int Unread => Feed.Unread;
    public bool HasError => Feed.Error != "";
    public bool IsHtml => Feed.Kind == "html";
    public string Status => HasError ? "⚠ " + Feed.Error
        : Feed.LastFetched == 0 ? "아직 안 가져옴"
        : "갱신 " + DateTimeOffset.FromUnixTimeSeconds(Feed.LastFetched).ToLocalTime().ToString("MM-dd HH:mm");
    public Avalonia.Media.IBrush? StatusBrush => HasError ? Avalonia.Media.Brushes.IndianRed : null;

    public bool Matches(string q) =>
        q == "" || new[] { Title, Url, Feed.Category }.Any(s => s.Contains(q, StringComparison.OrdinalIgnoreCase));
}

/// Downloads and caches picture-grid thumbnails, a few at a time.
public static class Thumbs
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 20 << 20 };
    static readonly SemaphoreSlim Gate = new(6);
    // ponytail: unbounded in-memory cache for the session; add an LRU if memory grows with long scrolling.
    static readonly Dictionary<string, Task<Bitmap?>> Cache = [];

    static Thumbs()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("rss-desktop/1.0");
        // ponytail: self-check instead of a desktop test project; runs in Debug on first use.
        System.Diagnostics.Debug.Assert(Soften([7, 7, 7, 7, 7, 7], 3, 2).All(v => v == 7)); // flat stays flat
        var dot = Soften([0, 0, 0, 0, 255, 0, 0, 0, 0], 3, 3);
        System.Diagnostics.Debug.Assert(dot[4] is > 0 and < 255 && dot[0] > 0 && dot[0] < dot[1]); // a dot spreads, fading out
    }

    /// gray: black-and-white, slightly blurred copy (YouTube thumbnails in the list and grid).
    public static Task<Bitmap?> Get(string url, int width = 480, bool gray = false)
    {
        var key = width + (gray ? " g " : " ") + url;
        lock (Cache)
        {
            if (!Cache.TryGetValue(key, out var t)) Cache[key] = t = Load(url, width, gray);
            return t;
        }
    }

    static async Task<Bitmap?> Load(string url, int width, bool gray)
    {
        await Gate.WaitAsync();
        try
        {
            using var ms = new MemoryStream(await Http.GetByteArrayAsync(url));
            if (!gray) return Bitmap.DecodeToWidth(ms, width);
            var wb = WriteableBitmap.DecodeToWidth(ms, width);
            Grayscale(wb);
            return wb;
        }
        catch (Exception) { return null; } // broken image = empty card, not an error
        finally { Gate.Release(); }
    }

    /// In place, Rec. 601 luma, then Soften. Only 32-bit BGRA/RGBA (what decoding gives); other formats stay in color.
    static void Grayscale(WriteableBitmap wb)
    {
        using var fb = wb.Lock();
        var bgra = fb.Format == Avalonia.Platform.PixelFormat.Bgra8888;
        if (!bgra && fb.Format != Avalonia.Platform.PixelFormat.Rgba8888) return;
        int w = fb.Size.Width, h = fb.Size.Height;
        var buf = new byte[fb.RowBytes * h];
        System.Runtime.InteropServices.Marshal.Copy(fb.Address, buf, 0, buf.Length);
        var luma = new byte[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var i = y * fb.RowBytes + x * 4;
                int r = buf[bgra ? i + 2 : i], g = buf[i + 1], b = buf[bgra ? i : i + 2];
                luma[y * w + x] = (byte)((r * 299 + g * 587 + b * 114) / 1000);
            }
        luma = Soften(luma, w, h);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var i = y * fb.RowBytes + x * 4;
                buf[i] = buf[i + 1] = buf[i + 2] = luma[y * w + x];
            }
        System.Runtime.InteropServices.Marshal.Copy(buf, 0, fb.Address, buf.Length);
    }

    // Binomial blur, sigma ≈ 1.2 px of the 480 px decode: hazy, yet text in the thumbnail stays readable.
    static readonly int[] Kernel = [1, 6, 15, 20, 15, 6, 1];

    /// Separable blur of a w×h single-channel image; edges repeat the border pixel.
    static byte[] Soften(byte[] px, int w, int h)
    {
        int r = Kernel.Length / 2, norm = Kernel.Sum() * Kernel.Sum();
        var rows = new int[px.Length];
        var res = new byte[px.Length];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var s = 0;
                for (var k = 0; k < Kernel.Length; k++) s += Kernel[k] * px[y * w + Math.Clamp(x + k - r, 0, w - 1)];
                rows[y * w + x] = s;
            }
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var s = 0;
                for (var k = 0; k < Kernel.Length; k++) s += Kernel[k] * rows[Math.Clamp(y + k - r, 0, h - 1) * w + x];
                res[y * w + x] = (byte)((s + norm / 2) / norm);
            }
        return res;
    }
}

/// Feed tree node: "전체", a folder (category path) or a feed.
public sealed class FeedNode(string title, long? feedId, string? group, string category, int unread, string error) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    Bitmap? _icon;
    public Bitmap? Icon { get => _icon; private set { _icon = value; PropertyChanged?.Invoke(this, new(nameof(Icon))); } }

    public async void LoadIcon(string iconUrl)
    {
        if (iconUrl != "") Icon = await Thumbs.Get(iconUrl, 32);
    }

    /// Site favicon at the conventional /favicon.ico of the feed's site (or the feed's own host).
    // ponytail: no <link rel="icon"> lookup; sites that only declare a custom icon path show no icon.
    public static string IconUrl(Feed f) =>
        Uri.TryCreate(f.SiteUrl != "" ? f.SiteUrl : f.Url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https"
            ? $"{u.Scheme}://{u.Host}/favicon.ico" : "";

    /// Top-level folders that act as views (Folo-like): their feeds show as a picture / thumbnail grid.
    public const string Pictures = "Pictures";
    public const string Videos = "Videos";
    /// Top folder of the Finance view; its "전체" shows the market dashboard (Markets.cs).
    public const string Finance = "Finance";
    public const string Sns = "SNS";

    /// View a folder path belongs to: "pictures", "videos", "finance", "sns" or "articles" (everything else).
    public static string ViewOf(string category) =>
        Under(category, Pictures) ? "pictures" : Under(category, Videos) ? "videos" : Under(category, Finance) ? "finance"
        : Under(category, Sns) ? "sns" : "articles";

    static bool Under(string category, string top) => category == top || category.StartsWith(top + "/");

    /// The path without a leading Pictures/Videos segment ("Pictures/space" → "space").
    public static string WithoutView(string category) =>
        ViewOf(category) == "articles" ? category : category.Contains('/') ? category[(category.IndexOf('/') + 1)..] : "";

    public string Title { get; } = title;
    public long? FeedId { get; } = feedId;
    /// Folder path for folder nodes; null for feeds and "전체".
    public string? Group { get; } = group;
    /// The folder a feed lives in, or the folder itself.
    public string Category { get; } = category;
    public int Unread { get; private set; } = unread;
    public string Error { get; } = error;
    public List<FeedNode> Children { get; } = [];
    public bool IsExpanded { get; set; }

    /// The "Starred" row: starred entries of the current view.
    public bool IsStarred { get; init; }
    /// Keyword group (keywords.md) for a row under a folder (FeedId null: the folder's direct feeds, folder path in Category)
    /// or under a top-level feed: those entries whose title matches the group.
    public string? Keyword { get; init; }
    public bool IsKeyword => Keyword != null;
    public string Key => IsStarred ? "starred" : Keyword is { } k ? (FeedId is { } i ? $"f{i}" : "c" + Category) + "k" + k
        : FeedId is { } id ? $"f{id}" : Group is { } g ? "c" + g : "all";
    public bool IsGroup => Group != null;
    public bool IsPictures => ViewOf(Category) == "pictures";
    public bool IsVideos => ViewOf(Category) == "videos";
    /// Shown as a grid of image cards.
    public bool IsMedia => IsPictures || IsVideos;
    public bool IsFolder => IsGroup && !IsMedia;
    public bool IsPictureGroup => IsGroup && IsPictures;
    public bool IsVideoGroup => IsGroup && IsVideos;
    public bool HasUnread => Unread > 0;
    public bool HasError => Error != "";
    public Avalonia.Media.FontWeight Weight => HasUnread ? Avalonia.Media.FontWeight.SemiBold : Avalonia.Media.FontWeight.Normal;

    public IEnumerable<FeedNode> Descendants() => Children.SelectMany(c => c.Descendants().Prepend(c));

    /// "전체", "Starred", then folders (nested by "/"), then feeds without a folder. Expanded folders stay expanded across reloads.
    public static List<FeedNode> Build(List<Feed> feeds, IReadOnlyDictionary<long, string> titles, ISet<string> expanded)
    {
        List<FeedNode> roots = [new("전체", null, null, "", feeds.Sum(f => f.Unread), ""), new("Starred", null, null, "", 0, "") { IsStarred = true }], loose = [];
        var groups = new Dictionary<string, FeedNode>();
        FeedNode Folder(string path)
        {
            if (groups.TryGetValue(path, out var g)) return g;
            var i = path.LastIndexOf('/');
            g = groups[path] = new FeedNode(path[(i + 1)..], null, path, path, 0, "") { IsExpanded = expanded.Contains("c" + path) };
            (i < 0 ? roots : Folder(path[..i]).Children).Add(g);
            return g;
        }
        foreach (var f in feeds)
        {
            var node = new FeedNode(titles[f.Id], f.Id, null, f.Category, f.Unread, f.Error);
            node.LoadIcon(IconUrl(f));
            (f.Category == "" ? loose : Folder(f.Category).Children).Add(node);
        }
        static int Sum(FeedNode n) => n.IsGroup ? n.Unread = n.Children.Sum(Sum) : n.Unread;
        foreach (var r in roots.Skip(2)) Sum(r);
        roots.AddRange(loose);
        return roots;
    }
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
