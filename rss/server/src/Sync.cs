// Syncs subscriptions and read/starred marks between machines through a git checkout (RSS_SYNC_DIR).
// Files: feeds.opml (subscriptions) and state.json (feed url → read/starred guids). Entries themselves are re-fetched.
using System.Diagnostics;
using System.Text.Json;

namespace RssServer;

public sealed class Sync(IStore store, Config cfg, Fetcher fetcher, ILogger<Sync> log) : BackgroundService
{
    public const string Message = "Sync RSS state";
    const string OpmlFile = "feeds.opml", StateFile = "state.json";

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" };

    public sealed class FeedMarks
    {
        public SortedSet<string> Read { get; init; } = new(StringComparer.Ordinal);
        public SortedSet<string> Starred { get; init; } = new(StringComparer.Ordinal);
    }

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

    /// Pull → merge files into the DB → write the union back → commit and push if anything changed.
    // ponytail: union merge — subscriptions and read/starred only ever get added across machines; deleting a feed,
    // marking unread or unstarring stays local. Needs per-mark timestamps if that ever matters.
    public async Task RunOnce(CancellationToken ct)
    {
        var dir = cfg.SyncDir;
        await Git(dir, ct, "fetch", "--quiet");
        await EnsureDedicated(dir, ct);
        // Safe: only our own files/commits can differ (checked above), and the DB still holds everything they had.
        await Git(dir, ct, "reset", "--hard", "--quiet", "@{u}");

        var (opmlPath, statePath) = (Path.Combine(dir, OpmlFile), Path.Combine(dir, StateFile));
        var added = 0;
        if (File.Exists(opmlPath))
        {
            await using var s = File.OpenRead(opmlPath);
            foreach (var it in Opml.Parse(s).Where(it => Api.ValidFeedUrl(it.Url)))
            {
                try { store.AddFeed(it.Url, it.Category); added++; }
                catch (DuplicateException) { }
            }
        }
        var marks = File.Exists(statePath)
            ? JsonSerializer.Deserialize<SortedDictionary<string, FeedMarks>>(await File.ReadAllTextAsync(statePath, ct), Json)!
            : [];
        store.ApplyMarks(ToMarks(marks));
        if (added > 0)
        {
            await fetcher.RefreshAll(ct);
            store.ApplyMarks(ToMarks(marks)); // entries of new feeds exist only now
        }

        foreach (var m in store.ListMarks())
        {
            if (!marks.TryGetValue(m.FeedUrl, out var fm)) marks[m.FeedUrl] = fm = new FeedMarks();
            if (m.Read) fm.Read.Add(m.Guid);
            if (m.Starred) fm.Starred.Add(m.Guid);
        }
        await File.WriteAllTextAsync(statePath, JsonSerializer.Serialize(marks, Json) + "\n", ct);
        await using (var s = File.Create(opmlPath))
        {
            // Ordered by url so both machines write identical files.
            var feeds = store.ListFeeds().OrderBy(f => f.Category, StringComparer.Ordinal).ThenBy(f => f.Url, StringComparer.Ordinal);
            Opml.Write(s, "rss subscriptions", feeds.Select(f => new OpmlItem(f.Url, f.Title, f.SiteUrl, f.Category)));
        }

        if ((await Git(dir, ct, "status", "--porcelain", "--", OpmlFile, StateFile)).Trim() == "") return;
        await Git(dir, ct, "add", "--", OpmlFile, StateFile);
        await Git(dir, ct, "commit", "--quiet", "-m", Message, "--", OpmlFile, StateFile);
        await Git(dir, ct, "push", "--quiet");
        log.LogInformation("sync: pushed (added {Added} feeds from remote)", added);
    }

    static IEnumerable<EntryMark> ToMarks(SortedDictionary<string, FeedMarks> marks) =>
        marks.SelectMany(kv => kv.Value.Read.Union(kv.Value.Starred).Select(g =>
            new EntryMark(kv.Key, g, kv.Value.Read.Contains(g), kv.Value.Starred.Contains(g))));

    /// Refuses to touch a checkout that has anyone else's work in it (the reset above would discard it).
    static async Task EnsureDedicated(string dir, CancellationToken ct)
    {
        // As configured (no autocrlf override), matching how the clone was checked out; otherwise every file looks modified.
        var dirty = await Run(dir, ct, ["status", "--porcelain", "--untracked-files=no", "--", ":/", ":!" + OpmlFile, ":!" + StateFile]);
        var foreign = (await Git(dir, ct, "log", "--format=%s", "@{u}..HEAD")).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Any(subject => subject != Message);
        if (dirty.Trim() != "" || foreign)
            throw new InvalidOperationException("RSS_SYNC_DIR has changes or commits not made by sync; point it at a dedicated clone");
    }

    // Files are written with LF on every OS; autocrlf would make git see phantom changes on Windows.
    static Task<string> Git(string dir, CancellationToken ct, params string[] args) => Run(dir, ct, ["-c", "core.autocrlf=false", .. args]);

    static async Task<string> Run(string dir, CancellationToken ct, string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["GIT_TERMINAL_PROMPT"] = "0"; // fail instead of waiting for a password nobody can type
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync(ct);
        var stderr = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)}: {(await stderr).Trim()}");
        return await stdout;
    }
}
