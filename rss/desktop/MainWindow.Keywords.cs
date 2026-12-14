namespace RssDesktop;

/// Keyword groups (Keywords.cs) shown as child rows under each feed that has unread entries matching them.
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

    async Task AddKeywordNodes(List<FeedNode> roots, ISet<string> expanded, ISet<string> hadKeywords)
    {
        if (_keywordHits == null || _keywordVersion != Keywords.Version) await ScanKeywords();
        foreach (var feed in roots.SelectMany(n => n.Descendants().Prepend(n)).Where(n => n.FeedId != null).ToList())
        {
            if (!_keywordHits!.TryGetValue(feed.FeedId!.Value, out var byGroup)) continue;
            foreach (var g in Keywords.Groups.Where(g => byGroup.ContainsKey(g.Name)))
                feed.Children.Add(new FeedNode(g.Name, feed.FeedId, null, feed.Category, byGroup[g.Name].Count(id => !_readSinceScan.Contains(id)), "")
                    { Keyword = g.Name });
            // New keyword rows show expanded; a feed the user collapsed stays collapsed.
            if (feed.Children.Count > 0) feed.IsExpanded = expanded.Contains(feed.Key) || !hadKeywords.Contains(feed.Key);
        }
    }

    void TrackRead(EntryItem item, bool read)
    {
        if (read) _readSinceScan.Add(item.Dto.Id);
        else _readSinceScan.Remove(item.Dto.Id);
    }

    /// All of a feed's entries (unread or not, per the filter) whose title matches the group; one page, no "더 보기".
    async Task<Page> KeywordPage(long feedId, string group, bool unread)
    {
        var list = new List<EntryDto>();
        string? next = null;
        do
        {
            var page = await _api!.Entries(feedId, null, null, unread, next, _oldestFirst, limit: 200);
            list.AddRange(page.Entries.Where(e => Keywords.Match(e.Title).Contains(group)));
            next = page.Next;
        } while (next != null && list.Count < 1000);
        return new Page(list, null);
    }
}
