using Microsoft.Extensions.Logging.Abstractions;
using static RssServer.Tests.Helpers;

namespace RssServer.Tests;

public class SyncTests
{
    const string Url = "https://feeds.invalid/rss";

    /// Two machines sharing one sync folder (as after a git pull), each with its own DB.
    static (Sync, IStore) Machine(TempDir tmp, string name, Dictionary<string, string>? env = null)
    {
        env ??= [];
        env["RSS_SYNC_DIR"] = tmp.Path;
        env["RSS_SYNC_MACHINE"] = name;
        var cfg = Cfg(env);
        var st = new SqliteStore(tmp.File(name + ".db"));
        return (new Sync(st, cfg, new Fetcher(st, cfg, NullLogger<Fetcher>.Instance), NullLogger<Sync>.Instance), st);
    }

    static void Entries(IStore st, long feedId) =>
        st.UpsertEntries(feedId, [new Entry(0, feedId, "g1", "", "One", "", 1, false, false, null), new Entry(0, feedId, "g2", "", "Two", "", 2, false, false, null)]);

    static Entry Get(IStore st, string title) => st.ListEntries(new EntryFilter(null, false, false, 10, null)).Single(e => e.Title == title);

    [Fact]
    public async Task NewestChangeWinsAcrossMachines()
    {
        var ct = TestContext.Current.CancellationToken;
        using var tmp = new TempDir();
        var (syncA, a) = Machine(tmp, "A-PC");
        var (syncB, b) = Machine(tmp, "b-pc");

        // A subscribes, reads and stars; B picks up the feed, then (once entries exist) the marks.
        var fa = a.AddFeed(Url, "tech");
        Entries(a, fa.Id);
        a.UpdateEntry(Get(a, "One").Id, read: true, starred: true);
        await syncA.RunOnce(ct, fetchNew: false);
        Assert.True(File.Exists(tmp.File("state/a-pc.json")));
        Assert.Contains(Url, File.ReadAllText(tmp.File("state/a-pc.json")));
        Assert.False(File.Exists(tmp.File("feeds.opml")));

        await syncB.RunOnce(ct, fetchNew: false);
        var fb = Assert.Single(b.ListFeeds());
        Assert.Equal("tech", fb.Category);
        Entries(b, fb.Id);
        await syncB.RunOnce(ct, fetchNew: false);
        Assert.True(Get(b, "One") is { Read: true, Starred: true });

        // B unstars and moves the feed later: both win on A.
        await Task.Delay(5, ct);
        b.UpdateEntry(Get(b, "One").Id, read: null, starred: false);
        b.SetCategory(fb.Id, "Videos/tech");
        await syncB.RunOnce(ct, fetchNew: false);
        await syncA.RunOnce(ct, fetchNew: false);
        Assert.False(Get(a, "One").Starred);
        Assert.Equal("Videos/tech", a.ListFeeds().Single().Category);

        // A's older state doesn't undo B's newer change on the next round.
        await syncB.RunOnce(ct, fetchNew: false);
        Assert.False(Get(b, "One").Starred);

        // A deletes the feed: B deletes it too, and it doesn't come back from B's file.
        await Task.Delay(5, ct);
        a.DeleteFeed(a.ListFeeds().Single().Id);
        await syncA.RunOnce(ct, fetchNew: false);
        await syncB.RunOnce(ct, fetchNew: false);
        await syncA.RunOnce(ct, fetchNew: false);
        Assert.Empty(b.ListFeeds());
        Assert.Empty(a.ListFeeds());

        // Re-subscribing later beats the old delete.
        await Task.Delay(5, ct);
        b.AddFeed(Url, "");
        await syncB.RunOnce(ct, fetchNew: false);
        await syncA.RunOnce(ct, fetchNew: false);
        Assert.Single(a.ListFeeds());
    }

    [Fact]
    public async Task ReadRecordsExpireButStarsStay()
    {
        var ct = TestContext.Current.CancellationToken;
        using var tmp = new TempDir();
        var (sync, st) = Machine(tmp, "a", new() { ["RSS_SYNC_READ_TTL"] = "1ms" });
        var f = st.AddFeed(Url, "");
        Entries(st, f.Id);
        st.UpdateEntry(Get(st, "One").Id, read: true, starred: null);
        st.UpdateEntry(Get(st, "Two").Id, read: null, starred: true);
        st.UpsertEntries(f.Id, [new Entry(0, f.Id, "g3", "", "Three", "", 3, false, false, null)]);
        st.UpdateEntry(Get(st, "Three").Id, read: null, starred: true);
        st.UpdateEntry(Get(st, "Three").Id, read: null, starred: false);
        await Task.Delay(20, ct);
        await sync.RunOnce(ct, fetchNew: false);

        var json = File.ReadAllText(tmp.File("state/a.json"));
        Assert.DoesNotContain("\"g1\"", json); // read 20ms ago, TTL 1ms → dropped from the file
        Assert.Contains("\"g2\"", json);       // starred → kept
        Assert.Contains("\"g3\"", json);       // unstar outlives the read TTL, or other machines keep the star forever
        Assert.True(Get(st, "One").Read);      // the DB itself keeps the read flag
    }

    [Fact]
    public async Task ProfilesDoNotSeeEachOther()
    {
        var ct = TestContext.Current.CancellationToken;
        using var tmp = new TempDir();
        var (syncA, a) = Machine(tmp, "a");
        var (syncW, w) = Machine(tmp, "w", new() { ["RSS_PROFILE"] = "work" });
        a.AddFeed(Url, "");
        await syncA.RunOnce(ct, fetchNew: false);
        await syncW.RunOnce(ct, fetchNew: false);

        Assert.Empty(w.ListFeeds());                              // default profile's file isn't merged into "work"
        Assert.True(File.Exists(tmp.File("state/work/w.json")));  // and "work" writes under its own folder
        Assert.Throws<ConfigException>(() => Cfg(new() { ["RSS_PROFILE"] = "Work Profile" }));
    }

    [Fact]
    public async Task StarredEntryReachesMachineThatNeverSawIt()
    {
        var ct = TestContext.Current.CancellationToken;
        using var tmp = new TempDir();
        var (syncA, a) = Machine(tmp, "a");
        var (syncB, b) = Machine(tmp, "b");
        var fa = a.AddFeed(Url, "");
        a.UpsertEntries(fa.Id, [new Entry(0, fa.Id, "old", "https://example.com/old", "Old post", "Kim", 5, false, false, null, "https://example.com/i.png")]);
        a.UpdateEntry(Get(a, "Old post").Id, read: true, starred: true);
        await syncA.RunOnce(ct, fetchNew: false);

        // B subscribes through sync but its own fetch never returns "old" (it left the feed): it still gets the starred entry.
        await syncB.RunOnce(ct, fetchNew: false);
        await syncB.RunOnce(ct, fetchNew: false);
        var e = Get(b, "Old post");
        Assert.True(e is { Starred: true, Read: true, Url: "https://example.com/old", Author: "Kim", Published: 5, Image: "https://example.com/i.png" });
    }

    [Fact]
    public async Task ReadWatermarkCoversExpiredRecords()
    {
        var ct = TestContext.Current.CancellationToken;
        using var tmp = new TempDir();
        var ttl = new Dictionary<string, string> { ["RSS_SYNC_READ_TTL"] = "1ms" };
        var (syncA, a) = Machine(tmp, "a", ttl);
        var (syncB, b) = Machine(tmp, "b", new(ttl));
        var fa = a.AddFeed(Url, "");
        var fb = b.AddFeed(Url, "");
        foreach (var (st, id) in new[] { (a, fa.Id), (b, fb.Id) })
            st.UpsertEntries(id, [new Entry(0, id, "g1", "", "One", "", 1, false, false, null), new Entry(0, id, "g2", "", "Two", "", 2, false, false, null),
                new Entry(0, id, "g3", "", "Three", "", 3, false, false, null)]);

        // B explicitly marks One unread; A reads Two (published 2). Both records expire before A writes its file.
        b.UpdateEntry(Get(b, "One").Id, read: false, starred: null);
        a.UpdateEntry(Get(a, "Two").Id, read: true, starred: null);
        await Task.Delay(20, ct);
        await syncA.RunOnce(ct, fetchNew: false);
        Assert.DoesNotContain("\"g2\"", File.ReadAllText(tmp.File("state/a.json")));

        await syncB.RunOnce(ct, fetchNew: false);
        Assert.True(Get(b, "Two").Read);    // the watermark itself
        Assert.False(Get(b, "One").Read);   // older, but B touched it → kept
        Assert.False(Get(b, "Three").Read); // newer than the watermark
    }
}
