using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using static RssServer.Tests.Helpers;

namespace RssServer.Tests;

public class SyncTests
{
    static string Git(string dir, params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        var err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, $"git {string.Join(' ', args)}: {err}");
        return output;
    }

    static (Sync, IStore) Machine(TempDir tmp, string name, string remote)
    {
        Git(tmp.Path, "clone", "--quiet", remote, name);
        var dir = tmp.File(name);
        Git(dir, "config", "user.email", "test@example.com");
        Git(dir, "config", "user.name", "test");
        var cfg = Cfg(new() { ["RSS_SYNC_DIR"] = dir });
        var st = new SqliteStore(tmp.File(name + ".db"));
        return (new Sync(st, cfg, new Fetcher(st, cfg, NullLogger<Fetcher>.Instance), NullLogger<Sync>.Instance), st);
    }

    [Fact]
    public async Task FeedsAndMarksTravelBetweenMachines()
    {
        var ct = TestContext.Current.CancellationToken;
        using var tmp = new TempDir();
        var remote = tmp.File("remote.git");
        Git(tmp.Path, "init", "--quiet", "--bare", "-b", "main", remote);
        Git(tmp.Path, "clone", "--quiet", remote, "seed");
        var seed = tmp.File("seed");
        Git(seed, "-c", "user.email=t@e", "-c", "user.name=t", "commit", "--quiet", "--allow-empty", "-m", "init");
        Git(seed, "push", "--quiet", "origin", "HEAD:main");

        var (syncA, a) = Machine(tmp, "a", remote);
        var (syncB, b) = Machine(tmp, "b", remote);
        const string url = "https://feeds.invalid/rss";

        // A reads and stars an entry, then syncs.
        var fa = a.AddFeed(url, "");
        a.UpsertEntries(fa.Id, [new Entry(0, fa.Id, "g1", "", "One", "", 1, false, false, null), new Entry(0, fa.Id, "g2", "", "Two", "", 2, false, false, null)]);
        var e1 = a.ListEntries(new EntryFilter(fa.Id, false, false, 10, null)).Single(e => e.Title == "One");
        a.UpdateEntry(e1.Id, read: true, starred: true);
        await syncA.RunOnce(ct);

        // B has the same entries but no subscription yet; after syncing it gets the feed, then the marks.
        await syncB.RunOnce(ct);
        var fb = Assert.Single(b.ListFeeds());
        Assert.Equal(url, fb.Url);
        b.UpsertEntries(fb.Id, [new Entry(0, fb.Id, "g1", "", "One", "", 1, false, false, null), new Entry(0, fb.Id, "g2", "", "Two", "", 2, false, false, null)]);
        await syncB.RunOnce(ct);
        var mark = Assert.Single(b.ListMarks());
        Assert.Equal(new EntryMark(url, "g1", true, true), mark);

        // B reads g2; A picks it up. Nothing changes on a second run → no new commit.
        var e2 = b.ListEntries(new EntryFilter(fb.Id, false, false, 10, null)).Single(e => e.Title == "Two");
        b.UpdateEntry(e2.Id, read: true, starred: null);
        await syncB.RunOnce(ct);
        await syncA.RunOnce(ct);
        Assert.Equal(2, a.ListMarks().Count);
        var commits = Git(remote, "rev-list", "--count", "main");
        await syncA.RunOnce(ct);
        await syncB.RunOnce(ct);
        Assert.Equal(commits, Git(remote, "rev-list", "--count", "main"));

        // A checkout with someone else's work is refused rather than reset.
        File.WriteAllText(tmp.File("a/other.txt"), "x");
        Git(tmp.File("a"), "add", "other.txt");
        await Assert.ThrowsAsync<InvalidOperationException>(() => syncA.RunOnce(ct));
        Assert.True(File.Exists(tmp.File("a/other.txt")));
    }
}
