// Syncs subscriptions and read/starred state between machines through files in RSS_SYNC_DIR (a folder in a git
// checkout the user commits/pulls/pushes by hand; the server never runs git).
//   state/<machine>.json  this machine's snapshot — each machine writes only its own file, so pulls never conflict
//   state/<profile>/<machine>.json  the same for a named profile (RSS_PROFILE); profiles never see each other's files
// An OPML copy for other readers comes from GET /api/v1/opml when needed; sync doesn't keep one.
// Every feed, deletion and read/starred flag carries a change time; the newest change wins.
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RssServer;

public sealed partial class Sync(IStore store, Config cfg, Fetcher fetcher, ILogger<Sync> log) : BackgroundService
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" };

    [GeneratedRegex("[^a-z0-9_-]+")]
    private static partial Regex Unsafe();

    /// File name for this machine ("My-PC" → "my-pc").
    string Machine => Unsafe().Replace(cfg.SyncMachine.ToLowerInvariant(), "-").Trim('-') is { Length: > 0 } m ? m : "machine";

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (cfg.SyncDir == "") return;
        using var timer = new PeriodicTimer(cfg.SyncInterval);
        try
        {
            do
            {
                try { await RunOnce(ct); }
                catch (Exception e) when (!ct.IsCancellationRequested) { log.LogError("sync: {Message}", e.Message); }
            }
            while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    /// One last write on shutdown, so the files are current before the user commits.
    public override async Task StopAsync(CancellationToken ct)
    {
        await base.StopAsync(ct);
        if (cfg.SyncDir == "") return;
        try { await RunOnce(CancellationToken.None, fetchNew: false); }
        catch (Exception e) { log.LogError("sync on shutdown: {Message}", e.Message); }
    }

    /// Merge every other machine's file into the DB, then rewrite this machine's file.
    public async Task RunOnce(CancellationToken ct, bool fetchNew = true)
    {
        var stateDir = cfg.Profile == "" ? Path.Combine(cfg.SyncDir, "state") : Path.Combine(cfg.SyncDir, "state", cfg.Profile);
        Directory.CreateDirectory(stateDir);
        var own = Path.GetFullPath(Path.Combine(stateDir, Machine + ".json"));

        var others = new List<SyncSnapshot>();
        foreach (var file in Directory.EnumerateFiles(stateDir, "*.json"))
        {
            if (Path.GetFullPath(file).Equals(own, StringComparison.OrdinalIgnoreCase)) continue;
            try { others.Add(JsonSerializer.Deserialize<SyncSnapshot>(await File.ReadAllTextAsync(file, ct), Json)!); }
            catch (JsonException e) { log.LogWarning("sync: skipping {File}: {Message}", Path.GetFileName(file), e.Message); } // e.g. conflict markers
        }
        var added = others.Sum(store.Merge);
        if (added > 0 && fetchNew)
        {
            await fetcher.RefreshAll(ct);
            foreach (var o in others) store.Merge(o); // marks for entries that only exist now
        }

        var now = DateTimeOffset.UtcNow;
        store.PruneTombstones((now - cfg.SyncDeleteTtl).ToUnixTimeMilliseconds());
        var snapshot = store.Export((now - cfg.SyncReadTtl).ToUnixTimeMilliseconds(), (now - cfg.SyncDeleteTtl).ToUnixTimeMilliseconds());
        await WriteIfChanged(own, JsonSerializer.Serialize(snapshot, Json) + "\n", ct);
        if (added > 0) log.LogInformation("sync: added {Added} feeds from other machines", added);
    }

    // Unchanged content keeps the file untouched, so git shows no diff.
    static async Task WriteIfChanged(string path, string text, CancellationToken ct)
    {
        if (File.Exists(path) && await File.ReadAllTextAsync(path, ct) == text) return;
        await File.WriteAllTextAsync(path, text, ct);
    }
}
