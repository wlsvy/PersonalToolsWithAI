namespace RssDesktop;

/// Keyword groups (Keywords.cs) shown as child rows under each folder (or folderless feed) with unread entries matching them.
partial class MainWindow
{
    /// feed id → group → ids of unread entries matching it at scan time. null = scan on the next LoadFeeds.
    Dictionary<long, Dictionary<string, HashSet<long>>>? _keywordHits;
    /// Entries marked read since the scan; subtracted from the counts instead of rescanning.
    readonly HashSet<long> _readSinceScan = [];
    int _keywordVersion = -1;

    // ponytail: one pass over all unread entries (capped); counts follow SetRead locally, rescans on refresh/read-all/file change.
    async Task ScanKeywords()
    {
        var groups = Keywords.Groups;
        _keywordVersion = Keywords.Version;
        _readSinceScan.Clear();
        var hits = new Dictionary<long, Dictionary<string, HashSet<long>>>();
        string? next = null;
        var seen = 0;
        while (groups.Count > 0 && seen < 10000)
        {
            var page = await _api!.Entries(null, null, null, true, next, limit: 200);
            foreach (var e in page.Entries)
                foreach (var g in Keywords.Match(e.Title))
                {
                    var byGroup = hits.TryGetValue(e.FeedId, out var b) ? b : hits[e.FeedId] = [];
                    (byGroup.TryGetValue(g, out var ids) ? ids : byGroup[g] = []).Add(e.Id);
                }
            seen += page.Entries.Count;
            if ((next = page.Next) == null) break;
        }
        _keywordHits = hits;
    }

    /// Keyword rows go under each folder (covering the feeds directly in it) and under top-level feeds that have no folder.
    async Task AddKeywordNodes(List<FeedNode> roots, ISet<string> expanded, ISet<string> hadKeywords)
    {
        if (_keywordHits == null || _keywordVersion != Keywords.Version) await ScanKeywords();
        foreach (var folder in roots.SelectMany(n => n.Descendants().Prepend(n)).Where(n => n.IsGroup).ToList())
            folder.Children.InsertRange(0, KeywordRows(DirectFeeds(folder), null, folder.Category));
        foreach (var feed in roots.Where(n => n.FeedId != null))
        {
            feed.Children.AddRange(KeywordRows([feed.FeedId!.Value], feed.FeedId, feed.Category));
            // New keyword rows show expanded; a feed the user collapsed stays collapsed.
            if (feed.Children.Count > 0) feed.IsExpanded = expanded.Contains(feed.Key) || !hadKeywords.Contains(feed.Key);
        }
    }

    static List<long> DirectFeeds(FeedNode folder) => [.. folder.Children.Where(c => c is { FeedId: not null, IsKeyword: false }).Select(c => c.FeedId!.Value)];

    /// One row per group that matched any of the feeds at scan time; the count drops as entries are read.
    List<FeedNode> KeywordRows(List<long> feeds, long? feedId, string category)
    {
        var hits = feeds.Select(id => _keywordHits!.GetValueOrDefault(id)).OfType<Dictionary<string, HashSet<long>>>().ToList();
        return [.. Keywords.Groups.Where(g => hits.Any(h => h.ContainsKey(g.Name))).Select(g =>
            new FeedNode(g.Name, feedId, null, category, hits.SelectMany(h => h.GetValueOrDefault(g.Name) ?? []).Count(id => !_readSinceScan.Contains(id)), "")
                { Keyword = g.Name })];
    }

    void TrackRead(EntryItem item, bool read)
    {
        if (read) _readSinceScan.Add(item.Dto.Id);
        else _readSinceScan.Remove(item.Dto.Id);
    }

    /// A keyword row's entries (unread or not, per the filter) whose title matches the group; one page, no "더 보기".
    async Task<Page> KeywordPage(FeedNode row, bool unread)
    {
        // Folder rows list the folder's direct feeds; the category query also returns subfolders, filtered out here.
        var folder = row.FeedId == null ? _feedRoots.SelectMany(n => n.Descendants().Prepend(n)).First(n => n.Group == row.Category) : null;
        var feeds = folder != null ? DirectFeeds(folder) : [row.FeedId!.Value];
        var list = new List<EntryDto>();
        string? next = null;
        do
        {
            var page = await _api!.Entries(row.FeedId, folder?.Group, null, unread, next, _oldestFirst, limit: 200);
            list.AddRange(page.Entries.Where(e => feeds.Contains(e.FeedId) && Keywords.Match(e.Title).Contains(row.Keyword!)));
            next = page.Next;
        } while (next != null && list.Count < 1000);
        return new Page(list, null);
    }
}
