using System.Security.Cryptography;
using System.Text;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace EditorDesktop;

public sealed record ImageResult(Bitmap? Bitmap, string? Error);

/// Web images for the image panel (editor/docs/images.md): downloaded once into a temp folder kept across runs,
/// decoded bitmaps held in memory. Both are count-capped and trimmed every FlushInterval, oldest-used first,
/// never touching what the panel shows. Call from the UI thread; network, disk and decoding run in the background.
sealed class ImageCache
{
    /// Caps and timing in one place so a settings.json entry can override them later (not wired now).
    public sealed record Options(int MemoryCap = 15, int DiskCap = 100, int FlushMinutes = 5, long MaxBytes = 20 * 1024 * 1024, int DecodeWidth = 1000);

    static readonly HttpClient Http = CreateHttp();
    static readonly SemaphoreSlim Downloads = new(4);

    readonly Options _options;
    readonly string _dir = Path.Combine(Path.GetTempPath(), "editor-images");
    readonly Dictionary<string, (Bitmap Bitmap, DateTime Used)> _memory = [];
    readonly Dictionary<string, Task<ImageResult>> _loading = [];
    HashSet<string> _shown = [];

    public ImageCache(Options options)
    {
        _options = options;
        new DispatcherTimer(TimeSpan.FromMinutes(options.FlushMinutes), DispatcherPriority.Background, (_, _) => Flush()).Start();
    }

    static HttpClient CreateHttp()
    {
        var http = new HttpClient(new SocketsHttpHandler { UseCookies = false }) { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("editor-desktop/1.0"); // some hosts refuse requests without one
        return http;
    }

    /// URLs the panel currently shows; Flush keeps them.
    public void SetShown(IEnumerable<string> urls) => _shown = [.. urls];

    public async Task<ImageResult> Get(string url)
    {
        if (_memory.TryGetValue(url, out var hit))
        {
            _memory[url] = (hit.Bitmap, DateTime.UtcNow);
            return new ImageResult(hit.Bitmap, null);
        }
        if (!_loading.TryGetValue(url, out var task))
        {
            task = Task.Run(() => Load(url));
            _loading[url] = task;
        }
        var result = await task;
        _loading.Remove(url);
        if (result.Bitmap is { } bitmap && !_memory.ContainsKey(url)) _memory[url] = (bitmap, DateTime.UtcNow);
        return result;
    }

    async Task<ImageResult> Load(string url)
    {
        var path = Path.Combine(_dir, Hash(url));
        try
        {
            if (File.Exists(path)) File.SetLastWriteTimeUtc(path, DateTime.UtcNow); // touch = recently used, for the disk trim
            else if (await Download(url, path) is { } error) return new ImageResult(null, error);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            return new ImageResult(null, e is TaskCanceledException ? "시간이 초과됐어요" : e.Message);
        }
        try { return new ImageResult(Decode(path), null); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            TryDelete(path); // a broken file must not stay cached
            return new ImageResult(null, "이미지로 읽을 수 없어요");
        }
    }

    /// null on success, otherwise why it was refused.
    async Task<string?> Download(string url, string path)
    {
        await Downloads.WaitAsync();
        try
        {
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode) return $"HTTP {(int)response.StatusCode}";
            if (response.Content.Headers.ContentType?.MediaType is { } type && !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                return $"이미지가 아니에요 ({type})";
            if (response.Content.Headers.ContentLength > _options.MaxBytes) return "너무 커요 (20MB 초과)";
            Directory.CreateDirectory(_dir);
            var part = path + ".part";
            await using (var source = await response.Content.ReadAsStreamAsync())
            await using (var target = File.Create(part))
            {
                var buffer = new byte[81920];
                long total = 0;
                int read;
                while ((read = await source.ReadAsync(buffer)) > 0)
                {
                    total += read;
                    if (total > _options.MaxBytes) break; // the server lied about (or omitted) the length
                    await target.WriteAsync(buffer.AsMemory(0, read));
                }
                if (total > _options.MaxBytes)
                {
                    target.Close();
                    TryDelete(part);
                    return "너무 커요 (20MB 초과)";
                }
            }
            File.Move(part, path, overwrite: true);
            return null;
        }
        finally
        {
            Downloads.Release();
        }
    }

    /// Full size unless wider than DecodeWidth; then decoded straight to that width (no full-size bitmap in memory).
    Bitmap Decode(string path)
    {
        using (var probe = File.OpenRead(path))
        {
            var full = new Bitmap(probe);
            if (full.PixelSize.Width <= _options.DecodeWidth) return full;
            full.Dispose();
        }
        using var stream = File.OpenRead(path);
        return Bitmap.DecodeToWidth(stream, _options.DecodeWidth);
    }

    /// Drops the oldest-used entries beyond the caps; shown images stay in memory.
    public void Flush()
    {
        foreach (var (url, entry) in _memory.Where(kv => !_shown.Contains(kv.Key)).OrderBy(kv => kv.Value.Used)
                     .Take(Math.Max(0, _memory.Count - _options.MemoryCap)).ToList())
        {
            _memory.Remove(url);
            entry.Bitmap.Dispose();
        }
        var dir = _dir;
        var cap = _options.DiskCap;
        _ = Task.Run(() =>
        {
            if (!Directory.Exists(dir)) return;
            var files = new DirectoryInfo(dir).GetFiles();
            foreach (var stale in files.Where(f => f.Name.EndsWith(".part", StringComparison.Ordinal) && f.LastWriteTimeUtc < DateTime.UtcNow.AddMinutes(-10)))
                TryDelete(stale.FullName);
            foreach (var old in files.Where(f => !f.Name.EndsWith(".part", StringComparison.Ordinal)).OrderByDescending(f => f.LastWriteTimeUtc).Skip(cap))
                TryDelete(old.FullName);
        });
    }

    static string Hash(string url) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url)));

    static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // in use or gone; the next flush retries
    }
}
