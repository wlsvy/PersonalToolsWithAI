// Domain types, the storage interface and its SQLite implementation (Microsoft.Data.Sqlite).
// Handlers and the fetcher depend on IStore only (user-confirmed decision, rss/docs/plan.ai.md).
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace RssServer;

public sealed class NotFoundException() : Exception("not found");
public sealed class DuplicateException() : Exception("duplicate");

public sealed record Feed(
    long Id, string Url, string Title, string SiteUrl, string Category, long LastFetched, string Error, int Unread,
    [property: JsonIgnore] string ETag, [property: JsonIgnore] string LastModified)
{
    /// "html" when the server builds this feed from an HTML list page (HtmlList), else "rss". Computed, not stored.
    public string Kind => HtmlList.Handles(Url) ? "html" : "rss";
}

/// What a fetch writes back to a feed.
public sealed record FeedMeta(string Title, string SiteUrl, string ETag, string LastModified, long LastFetched, string Error);

public sealed record Entry(
    long Id, long FeedId, [property: JsonIgnore] string Guid, string Url, string Title, string Author, long Published,
    bool Read, bool Starred, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Content, string Image = "");

/// Points at the last entry of a page; the next page starts after it.
public readonly record struct Cursor(long Published, long Id);

/// Category matches that folder and everything nested below it ("a" matches "a" and "a/b", not "ab").
public sealed record EntryFilter(long? FeedId, bool Unread, bool Starred, int Limit, Cursor? Before, string? Category = null, IReadOnlyList<string>? Exclude = null, bool Oldest = false);

public sealed record UnreadCount(long FeedId, int Count);

public interface IStore
{
    List<Feed> ListFeeds();
    Feed GetFeed(long id);
    Feed AddFeed(string url, string category);
    void DeleteFeed(long id);
    void UpdateFeedMeta(long id, FeedMeta m);
    void UpsertEntries(long feedId, IEnumerable<Entry> entries);
    List<Entry> ListEntries(EntryFilter f);
    Entry GetEntry(long id);
    /// Cached article content for an entry ("" = not fetched yet); throws NotFoundException for unknown ids.
    string GetArticle(long id);
    void SetArticle(long id, string html);
    void UpdateEntry(long id, bool? read, bool? starred);
    void MarkAllRead(long? feedId, string? category = null, IReadOnlyList<string>? exclude = null);
    void SetCategory(long feedId, string category);
    /// Moves a folder (and its subfolders) to a new path; returns the number of feeds moved.
    int RenameCategory(string from, string to);

    /// Everything another machine needs: all feeds, deletions and unstars since deletedSince, and read changes since
    /// changedSince (stars are always included so they never expire; unstars get the longer TTL so a machine that
    /// syncs only now and then still sees them).
    SyncSnapshot Export(long changedSince, long deletedSince);
    /// Applies another machine's snapshot, newest change wins per feed / flag. Returns how many feeds were added.
    int Merge(SyncSnapshot remote);
    /// Forgets deletions older than the cutoff (Unix ms).
    void PruneTombstones(long before);
    (List<UnreadCount> Feeds, int Total) UnreadCounts();
}

/// Sync snapshot of one machine: subscriptions, deletions and recent read/starred changes, each with its change time (Unix ms).
/// ReadUntil = newest published time (Unix s) among this feed's read entries; other machines mark older untouched entries read.
public sealed record SyncFeed(string Url, string Title, string SiteUrl, string Category, long Updated, long ReadUntil = 0);
/// Starred marks also carry the entry itself (url, title, author, published, image), so a machine that never saw the
/// entry (it left the feed before that machine fetched it) can still create it. Empty on other marks and in old files.
public sealed record SyncMark(string FeedUrl, string Guid, bool Read, long ReadAt, bool Starred, long StarredAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string Url = "",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string Title = "",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string Author = "",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long Published = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] string Image = "");
public sealed record SyncSnapshot(List<SyncFeed> Feeds, SortedDictionary<string, long> Deleted, List<SyncMark> Marks);

public sealed class SqliteStore : IStore
{
    readonly string _cs;

    /// Opens (or creates) the database at path and applies pending migrations.
    public SqliteStore(string path)
    {
        _cs = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, DefaultTimeout = 5 }.ToString();
        using var c = Open();
        Exec(c, "PRAGMA journal_mode=WAL");
        Migrate(c);
    }

    SqliteConnection Open()
    {
        var c = new SqliteConnection(_cs);
        c.Open();
        return c;
    }

    /// Parameters are named $0, $1, ... in argument order.
    static SqliteCommand Cmd(SqliteConnection c, string sql, params object?[] args)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        for (var i = 0; i < args.Length; i++) cmd.Parameters.AddWithValue("$" + i, args[i] ?? DBNull.Value);
        return cmd;
    }

    static int Exec(SqliteConnection c, string sql, params object?[] args)
    {
        using var cmd = Cmd(c, sql, args);
        return cmd.ExecuteNonQuery();
    }

    /// Runs migrations/NNNN_*.sql whose number is above PRAGMA user_version.
    static void Migrate(SqliteConnection c)
    {
        var asm = typeof(SqliteStore).Assembly;
        var files = asm.GetManifestResourceNames().Where(n => n.StartsWith("migrations/")).Order(StringComparer.Ordinal).ToArray();
        using (var v = Cmd(c, "PRAGMA user_version"))
        {
            var version = Convert.ToInt32(v.ExecuteScalar());
            for (var i = version; i < files.Length; i++)
            {
                using var reader = new StreamReader(asm.GetManifestResourceStream(files[i])!);
                using var tx = c.BeginTransaction();
                try { Exec(c, reader.ReadToEnd()); }
                catch (SqliteException e) { throw new InvalidOperationException($"migration {files[i]}: {e.Message}", e); }
                Exec(c, $"PRAGMA user_version = {i + 1}");
                tx.Commit();
            }
        }
    }

    const string FeedCols = """
        f.id, f.url, f.title, f.site_url, f.category, f.etag, f.last_modified, f.last_fetched, f.error,
        (SELECT COUNT(*) FROM entries e WHERE e.feed_id = f.id AND e.read = 0)
        """;

    static Feed ReadFeed(SqliteDataReader r) => new(
        r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt64(7), r.GetString(8),
        r.GetInt32(9), r.GetString(5), r.GetString(6));

    public List<Feed> ListFeeds()
    {
        using var c = Open();
        using var r = Cmd(c, $"SELECT {FeedCols} FROM feeds f ORDER BY f.category, f.title, f.id").ExecuteReader();
        var feeds = new List<Feed>();
        while (r.Read()) feeds.Add(ReadFeed(r));
        return feeds;
    }

    public Feed GetFeed(long id)
    {
        using var c = Open();
        using var r = Cmd(c, $"SELECT {FeedCols} FROM feeds f WHERE f.id = $0", id).ExecuteReader();
        return r.Read() ? ReadFeed(r) : throw new NotFoundException();
    }

    public Feed AddFeed(string url, string category)
    {
        using (var c = Open())
        {
            var id = Cmd(c, "INSERT INTO feeds (url, category, updated_at) VALUES ($0, $1, $2) ON CONFLICT (url) DO NOTHING RETURNING id",
                url, category, Now()).ExecuteScalar();
            if (id is null) throw new DuplicateException();
            Exec(c, "DELETE FROM feed_tombstones WHERE url = $0", url);
            return GetFeed((long)id);
        }
    }

    public void DeleteFeed(long id)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        Exec(c, """
            INSERT INTO feed_tombstones (url, deleted_at) SELECT url, $1 FROM feeds WHERE id = $0
            ON CONFLICT (url) DO UPDATE SET deleted_at = excluded.deleted_at
            """, id, Now());
        ExpectRow(Exec(c, "DELETE FROM feeds WHERE id = $0", id));
        tx.Commit();
    }

    public void UpdateFeedMeta(long id, FeedMeta m)
    {
        using var c = Open();
        ExpectRow(Exec(c,
            "UPDATE feeds SET title = $0, site_url = $1, etag = $2, last_modified = $3, last_fetched = $4, error = $5 WHERE id = $6",
            m.Title, m.SiteUrl, m.ETag, m.LastModified, m.LastFetched, m.Error, id));
    }

    /// Inserts new entries and refreshes text fields of known ones, leaving read/starred untouched.
    public void UpsertEntries(long feedId, IEnumerable<Entry> entries)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        foreach (var e in entries)
        {
            Exec(c, """
                INSERT INTO entries (feed_id, guid, url, title, author, content, published, image) VALUES ($0, $1, $2, $3, $4, $5, $6, $7)
                ON CONFLICT (feed_id, guid) DO UPDATE SET
                    url = excluded.url, title = excluded.title, author = excluded.author, content = excluded.content, image = excluded.image
                """, feedId, e.Guid, e.Url, e.Title, e.Author, e.Content ?? "", e.Published, e.Image);
        }
        tx.Commit();
    }

    public List<Entry> ListEntries(EntryFilter f)
    {
        var where = new List<string>();
        var args = new List<object?>();
        string Arg(object? v) { args.Add(v); return "$" + (args.Count - 1); }

        if (f.FeedId is { } feed) where.Add($"feed_id = {Arg(feed)}");
        if (f.Category is { } cat) where.Add($"feed_id IN (SELECT id FROM feeds WHERE {InCategory(Arg(cat))})");
        foreach (var x in f.Exclude ?? []) where.Add($"feed_id NOT IN (SELECT id FROM feeds WHERE {InCategory(Arg(x))})");
        if (f.Unread) where.Add("read = 0");
        if (f.Starred) where.Add("starred = 1");
        // Before = the page cursor; it points past the last row in the current sort direction.
        var (cmp, dir) = f.Oldest ? (">", "ASC") : ("<", "DESC");
        if (f.Before is { } b) where.Add($"(published {cmp} {Arg(b.Published)} OR (published = {Arg(b.Published)} AND id {cmp} {Arg(b.Id)}))");
        var sql = "SELECT id, feed_id, url, title, author, published, read, starred, image FROM entries";
        if (where.Count > 0) sql += " WHERE " + string.Join(" AND ", where);
        sql += $" ORDER BY published {dir}, id {dir} LIMIT {Arg(f.Limit)}";

        using var c = Open();
        using var r = Cmd(c, sql, [.. args]).ExecuteReader();
        var entries = new List<Entry>();
        while (r.Read())
        {
            entries.Add(new Entry(r.GetInt64(0), r.GetInt64(1), "", r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt64(5),
                r.GetBoolean(6), r.GetBoolean(7), null, r.GetString(8)));
        }
        return entries;
    }

    public string GetArticle(long id)
    {
        using var c = Open();
        return Cmd(c, "SELECT article FROM entries WHERE id = $0", id).ExecuteScalar() as string ?? throw new NotFoundException();
    }

    public void SetArticle(long id, string html)
    {
        using var c = Open();
        ExpectRow(Exec(c, "UPDATE entries SET article = $0 WHERE id = $1", html, id));
    }

    public Entry GetEntry(long id)
    {
        using var c = Open();
        using var r = Cmd(c,
            "SELECT id, feed_id, guid, url, title, author, published, read, starred, content, image FROM entries WHERE id = $0", id).ExecuteReader();
        if (!r.Read()) throw new NotFoundException();
        return new Entry(r.GetInt64(0), r.GetInt64(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), r.GetInt64(6),
            r.GetBoolean(7), r.GetBoolean(8), r.GetString(9), r.GetString(10));
    }

    public void UpdateEntry(long id, bool? read, bool? starred)
    {
        if (read is null && starred is null)
        {
            GetEntry(id);
            return;
        }
        using var c = Open();
        ExpectRow(Exec(c, """
            UPDATE entries SET
                read = COALESCE($0, read), read_at = CASE WHEN $0 IS NULL THEN read_at ELSE $3 END,
                starred = COALESCE($1, starred), starred_at = CASE WHEN $1 IS NULL THEN starred_at ELSE $3 END
            WHERE id = $2
            """, read, starred, id, Now()));
    }

    public void MarkAllRead(long? feedId, string? category = null, IReadOnlyList<string>? exclude = null)
    {
        using var c = Open();
        // The change time is the last parameter so the scope's own parameters keep their $0.. positions.
        if (feedId is not null) Exec(c, "UPDATE entries SET read = 1, read_at = $1 WHERE read = 0 AND feed_id = $0", feedId, Now());
        else if (category is not null)
            Exec(c, $"UPDATE entries SET read = 1, read_at = $1 WHERE read = 0 AND feed_id IN (SELECT id FROM feeds WHERE {InCategory("$0")})", category, Now());
        else
        {
            var ex = exclude ?? [];
            var sql = $"UPDATE entries SET read = 1, read_at = ${ex.Count} WHERE read = 0"
                + string.Concat(ex.Select((_, i) => $" AND feed_id NOT IN (SELECT id FROM feeds WHERE {InCategory("$" + i)})"));
            Exec(c, sql, [.. ex, Now()]);
        }
    }

    // substr instead of LIKE so '%' and '_' in folder names match literally.
    static string InCategory(string p) => $"(category = {p} OR substr(category, 1, length({p}) + 1) = {p} || '/')";

    public void SetCategory(long feedId, string category)
    {
        using var c = Open();
        ExpectRow(Exec(c, "UPDATE feeds SET category = $0, updated_at = $2 WHERE id = $1", category, feedId, Now()));
    }

    public int RenameCategory(string from, string to)
    {
        using var c = Open();
        // to = "" lifts the folder's contents one level up ("a/b" → "b") instead of leaving a leading "/".
        return Exec(c, $"""
            UPDATE feeds SET updated_at = $2, category = CASE
                WHEN category = $0 THEN $1
                WHEN $1 = '' THEN substr(category, length($0) + 2)
                ELSE $1 || substr(category, length($0) + 1) END
            WHERE {InCategory("$0")}
            """, from, to, Now());
    }

    public (List<UnreadCount> Feeds, int Total) UnreadCounts()
    {
        using var c = Open();
        using var r = Cmd(c, "SELECT feed_id, COUNT(*) FROM entries WHERE read = 0 GROUP BY feed_id ORDER BY feed_id").ExecuteReader();
        var counts = new List<UnreadCount>();
        while (r.Read()) counts.Add(new UnreadCount(r.GetInt64(0), r.GetInt32(1)));
        return (counts, counts.Sum(x => x.Count));
    }


    // ponytail: wall-clock last-writer-wins; machines with skewed clocks can lose a near-simultaneous change.
    static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public SyncSnapshot Export(long changedSince, long deletedSince)
    {
        using var c = Open();
        var feeds = new List<SyncFeed>();
        using (var r = Cmd(c, """
            SELECT url, title, site_url, category, updated_at,
                (SELECT COALESCE(MAX(e.published), 0) FROM entries e WHERE e.feed_id = f.id AND e.read = 1)
            FROM feeds f ORDER BY url
            """).ExecuteReader())
            while (r.Read()) feeds.Add(new SyncFeed(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt64(4), r.GetInt64(5)));
        var deleted = new SortedDictionary<string, long>(StringComparer.Ordinal);
        using (var r = Cmd(c, "SELECT url, deleted_at FROM feed_tombstones WHERE deleted_at >= $0", deletedSince).ExecuteReader())
            while (r.Read()) deleted[r.GetString(0)] = r.GetInt64(1);
        var marks = new List<SyncMark>();
        using (var r = Cmd(c, """
            SELECT f.url, e.guid, e.read, e.read_at, e.starred, e.starred_at, e.url, e.title, e.author, e.published, e.image
            FROM entries e JOIN feeds f ON f.id = e.feed_id
            WHERE e.read_at >= $0 OR e.starred = 1 OR e.starred_at >= $1
            ORDER BY f.url, e.guid
            """, changedSince, deletedSince).ExecuteReader())
        {
            while (r.Read())
            {
                var (read, readAt) = r.GetInt64(3) >= changedSince ? (r.GetBoolean(2), r.GetInt64(3)) : (false, 0L); // expired read record
                var mark = new SyncMark(r.GetString(0), r.GetString(1), read, readAt, r.GetBoolean(4), r.GetInt64(5));
                if (mark.Starred) mark = mark with { Url = r.GetString(6), Title = r.GetString(7), Author = r.GetString(8), Published = r.GetInt64(9), Image = r.GetString(10) };
                marks.Add(mark);
            }
        }
        return new SyncSnapshot(feeds, deleted, marks);
    }

    public int Merge(SyncSnapshot remote)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        var added = 0;
        long? Scalar(string sql, params object?[] args) => Cmd(c, sql, args).ExecuteScalar() is long v ? v : null;

        foreach (var f in remote.Feeds)
        {
            var localUpdated = Scalar("SELECT updated_at FROM feeds WHERE url = $0", f.Url);
            if (localUpdated is null)
            {
                if (Scalar("SELECT deleted_at FROM feed_tombstones WHERE url = $0", f.Url) is { } gone && gone >= f.Updated) continue;
                Exec(c, "INSERT INTO feeds (url, title, site_url, category, updated_at) VALUES ($0, $1, $2, $3, $4)",
                    f.Url, f.Title, f.SiteUrl, f.Category, f.Updated);
                Exec(c, "DELETE FROM feed_tombstones WHERE url = $0", f.Url);
                added++;
            }
            else if (f.Updated > localUpdated)
            {
                Exec(c, "UPDATE feeds SET category = $1, updated_at = $2 WHERE url = $0", f.Url, f.Category, f.Updated);
            }
        }
        foreach (var (url, at) in remote.Deleted)
        {
            // A delete loses to a later (re)subscribe or folder change on this machine.
            Exec(c, "DELETE FROM feeds WHERE url = $0 AND updated_at < $1", url, at);
            Exec(c, """
                INSERT INTO feed_tombstones (url, deleted_at) SELECT $0, $1 WHERE NOT EXISTS (SELECT 1 FROM feeds WHERE url = $0)
                ON CONFLICT (url) DO UPDATE SET deleted_at = max(deleted_at, excluded.deleted_at)
                """, url, at);
        }
        // Read watermark: covers reads whose per-entry record already expired (read TTL). Only entries nobody has
        // touched here (read_at = 0) follow it, so an explicit "mark unread" on this machine is never undone.
        foreach (var f in remote.Feeds.Where(f => f.ReadUntil > 0))
        {
            Exec(c, """
                UPDATE entries SET read = 1
                WHERE read = 0 AND read_at = 0 AND published <= $1 AND feed_id = (SELECT id FROM feeds WHERE url = $0)
                """, f.Url, f.ReadUntil);
        }
        foreach (var m in remote.Marks)
        {
            // A starred entry this machine never saw: create it (only under a feed subscribed here). Body comes later
            // from GET /entries/{id}/article; a later fetch of the same item just refreshes the text fields.
            if (m.Starred && (m.Url != "" || m.Title != ""))
            {
                Exec(c, """
                    INSERT INTO entries (feed_id, guid, url, title, author, published, image, read, read_at, starred, starred_at)
                    SELECT id, $1, $2, $3, $4, $5, $6, $7, $8, 1, $9 FROM feeds WHERE url = $0
                    ON CONFLICT (feed_id, guid) DO NOTHING
                    """, m.FeedUrl, m.Guid, m.Url, m.Title, m.Author, m.Published, m.Image, m.Read, m.ReadAt, m.StarredAt);
            }
            const string entry = "guid = $2 AND feed_id = (SELECT id FROM feeds WHERE url = $3)";
            if (m.ReadAt > 0) Exec(c, $"UPDATE entries SET read = $0, read_at = $1 WHERE {entry} AND read_at < $1", m.Read, m.ReadAt, m.Guid, m.FeedUrl);
            if (m.StarredAt > 0) Exec(c, $"UPDATE entries SET starred = $0, starred_at = $1 WHERE {entry} AND starred_at < $1", m.Starred, m.StarredAt, m.Guid, m.FeedUrl);
        }
        tx.Commit();
        return added;
    }

    public void PruneTombstones(long before)
    {
        using var c = Open();
        Exec(c, "DELETE FROM feed_tombstones WHERE deleted_at < $0", before);
    }

    static void ExpectRow(int affected)
    {
        if (affected == 0) throw new NotFoundException();
    }
}
