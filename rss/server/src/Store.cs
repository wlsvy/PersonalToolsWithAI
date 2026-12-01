// Domain types, the storage interface and its SQLite implementation (Microsoft.Data.Sqlite).
// Handlers and the fetcher depend on IStore only (user-confirmed decision, rss/docs/plan.ai.md).
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace RssServer;

public sealed class NotFoundException() : Exception("not found");
public sealed class DuplicateException() : Exception("duplicate");

public sealed record Feed(
    long Id, string Url, string Title, string SiteUrl, string Category, long LastFetched, string Error, int Unread,
    [property: JsonIgnore] string ETag, [property: JsonIgnore] string LastModified);

/// What a fetch writes back to a feed.
public sealed record FeedMeta(string Title, string SiteUrl, string ETag, string LastModified, long LastFetched, string Error);

public sealed record Entry(
    long Id, long FeedId, [property: JsonIgnore] string Guid, string Url, string Title, string Author, long Published,
    bool Read, bool Starred, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Content, string Image = "");

/// Points at the last entry of a page; the next page starts after it.
public readonly record struct Cursor(long Published, long Id);

/// Category matches that folder and everything nested below it ("a" matches "a" and "a/b", not "ab").
public sealed record EntryFilter(long? FeedId, bool Unread, bool Starred, int Limit, Cursor? Before, string? Category = null);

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
    void UpdateEntry(long id, bool? read, bool? starred);
    void MarkAllRead(long? feedId, string? category = null);
    void SetCategory(long feedId, string category);
    /// Moves a folder (and its subfolders) to a new path; returns the number of feeds moved.
    int RenameCategory(string from, string to);
    (List<UnreadCount> Feeds, int Total) UnreadCounts();
    /// Entries that are read or starred, keyed by feed url + guid (stable across machines).
    List<EntryMark> ListMarks();
    /// Sets read/starred on matching entries; never clears a flag.
    void ApplyMarks(IEnumerable<EntryMark> marks);
}

public sealed record EntryMark(string FeedUrl, string Guid, bool Read, bool Starred);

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
            var id = Cmd(c, "INSERT INTO feeds (url, category) VALUES ($0, $1) ON CONFLICT (url) DO NOTHING RETURNING id", url, category)
                .ExecuteScalar();
            if (id is null) throw new DuplicateException();
            return GetFeed((long)id);
        }
    }

    public void DeleteFeed(long id)
    {
        using var c = Open();
        ExpectRow(Exec(c, "DELETE FROM feeds WHERE id = $0", id));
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
        if (f.Unread) where.Add("read = 0");
        if (f.Starred) where.Add("starred = 1");
        if (f.Before is { } b) where.Add($"(published < {Arg(b.Published)} OR (published = {Arg(b.Published)} AND id < {Arg(b.Id)}))");
        var sql = "SELECT id, feed_id, url, title, author, published, read, starred, image FROM entries";
        if (where.Count > 0) sql += " WHERE " + string.Join(" AND ", where);
        sql += $" ORDER BY published DESC, id DESC LIMIT {Arg(f.Limit)}";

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
        ExpectRow(Exec(c, "UPDATE entries SET read = COALESCE($0, read), starred = COALESCE($1, starred) WHERE id = $2", read, starred, id));
    }

    public void MarkAllRead(long? feedId, string? category = null)
    {
        using var c = Open();
        if (feedId is not null) Exec(c, "UPDATE entries SET read = 1 WHERE read = 0 AND feed_id = $0", feedId);
        else if (category is not null) Exec(c, $"UPDATE entries SET read = 1 WHERE read = 0 AND feed_id IN (SELECT id FROM feeds WHERE {InCategory("$0")})", category);
        else Exec(c, "UPDATE entries SET read = 1 WHERE read = 0");
    }

    // substr instead of LIKE so '%' and '_' in folder names match literally.
    static string InCategory(string p) => $"(category = {p} OR substr(category, 1, length({p}) + 1) = {p} || '/')";

    public void SetCategory(long feedId, string category)
    {
        using var c = Open();
        ExpectRow(Exec(c, "UPDATE feeds SET category = $0 WHERE id = $1", category, feedId));
    }

    public int RenameCategory(string from, string to)
    {
        using var c = Open();
        // to = "" lifts the folder's contents one level up ("a/b" → "b") instead of leaving a leading "/".
        return Exec(c, $"""
            UPDATE feeds SET category = CASE
                WHEN category = $0 THEN $1
                WHEN $1 = '' THEN substr(category, length($0) + 2)
                ELSE $1 || substr(category, length($0) + 1) END
            WHERE {InCategory("$0")}
            """, from, to);
    }

    public (List<UnreadCount> Feeds, int Total) UnreadCounts()
    {
        using var c = Open();
        using var r = Cmd(c, "SELECT feed_id, COUNT(*) FROM entries WHERE read = 0 GROUP BY feed_id ORDER BY feed_id").ExecuteReader();
        var counts = new List<UnreadCount>();
        while (r.Read()) counts.Add(new UnreadCount(r.GetInt64(0), r.GetInt32(1)));
        return (counts, counts.Sum(x => x.Count));
    }

    public List<EntryMark> ListMarks()
    {
        using var c = Open();
        using var r = Cmd(c, """
            SELECT f.url, e.guid, e.read, e.starred FROM entries e JOIN feeds f ON f.id = e.feed_id
            WHERE e.read = 1 OR e.starred = 1
            """).ExecuteReader();
        var marks = new List<EntryMark>();
        while (r.Read()) marks.Add(new EntryMark(r.GetString(0), r.GetString(1), r.GetBoolean(2), r.GetBoolean(3)));
        return marks;
    }

    public void ApplyMarks(IEnumerable<EntryMark> marks)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        foreach (var m in marks)
        {
            Exec(c, """
                UPDATE entries SET read = read OR $0, starred = starred OR $1
                WHERE guid = $2 AND feed_id = (SELECT id FROM feeds WHERE url = $3)
                """, m.Read, m.Starred, m.Guid, m.FeedUrl);
        }
        tx.Commit();
    }

    static void ExpectRow(int affected)
    {
        if (affected == 0) throw new NotFoundException();
    }
}
