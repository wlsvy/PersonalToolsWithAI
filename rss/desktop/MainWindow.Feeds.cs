using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RssDesktop;

partial class MainWindow
{
    async Task LoadFeeds()
    {
        if (_api == null) throw new InvalidOperationException("먼저 연결하세요.");
        var feeds = await _api.Feeds();
        _feedTitles = feeds.ToDictionary(f => f.Id, f => f.Title == "" ? f.Url : f.Title);
        _feedIcons = feeds.ToDictionary(f => f.Id, FeedNode.IconUrl);
        var keep = SelectedNodes.Select(n => n.Key).ToList() is { Count: > 0 } k ? k : ["all"];
        var expanded = _feedRoots.SelectMany(n => n.Descendants().Prepend(n)).Where(n => n.IsExpanded).Select(n => n.Key).ToHashSet();
        var hadKeywords = _feedRoots.SelectMany(n => n.Descendants()).Where(n => n.IsKeyword).Select(n => $"f{n.FeedId}").ToHashSet();
        UpdateViewBar(feeds);
        _feedRoots = FeedNode.Build([.. feeds.Where(f => _view == "all" || FeedNode.ViewOf(f.Category) == _view)], _feedTitles, expanded);
        // Videos/SNS views: the lone top folder adds nothing, so its children sit at the top level.
        if (_view switch { "videos" => FeedNode.Videos, "sns" => FeedNode.Sns, _ => null } is { } lone
            && _feedRoots.FirstOrDefault(n => n.Group == lone) is { } top)
        {
            var i = _feedRoots.IndexOf(top);
            _feedRoots.RemoveAt(i);
            _feedRoots.InsertRange(i, top.Children);
        }
        await AddKeywordNodes(_feedRoots, expanded, hadKeywords);
        _suppressFeedSelection = true;
        FeedTree.ItemsSource = _feedRoots;
        // Keeps a multi-row selection across reloads (reading an entry reloads the tree for its counts).
        var kept = keep.Select(key => _feedRoots.SelectMany(n => n.Descendants().Prepend(n)).FirstOrDefault(n => n.Key == key)).OfType<FeedNode>().ToList();
        FeedTree.SelectedItem = kept.FirstOrDefault() ?? _feedRoots[0];
        foreach (var n in kept.Skip(1)) FeedTree.SelectedItems.Add(n);
        _suppressFeedSelection = false;
    }

    async Task LoadEntries(bool reset)
    {
        if (_api == null) return;
        var node = SelectedNode;
        // Finance view's "전체" is the market dashboard; its Starred and feeds list entries as usual.
        MarketsPage.IsVisible = _view == "finance" && node is null or { Key: "all" };
        if (MarketsPage.IsVisible)
        {
            var (range, bar) = (MarketRange.SelectedIndex, MarketBar.SelectedIndex);
            MarketsNote.Text = Markets.Describe(range, bar);
            MarketCards.ItemsSource = await Markets.Load(range, bar);
            return;
        }
        var (category, exclude) = Scope(node);
        var starred = node?.IsStarred == true;
        if (reset) SetGridMode(node is { Key: "all" } || starred ? _view is "pictures" or "videos" : node?.IsMedia == true);
        // Starred lists read entries too: the unread-only filter doesn't apply there.
        var page = node is { IsKeyword: true }
            ? await KeywordPage(node, UnreadOnly.IsChecked == true)
            : await _api.Entries(node?.FeedId, category, exclude, UnreadOnly.IsChecked == true && !starred, reset ? null : _next,
                _oldestFirst, starred);
        if (reset) _entries.Clear();
        foreach (var dto in page.Entries)
        {
            var item = new EntryItem(dto, _feedTitles.GetValueOrDefault(dto.FeedId, ""));
            item.LoadImages(_feedIcons.GetValueOrDefault(dto.FeedId, ""));
            _entries.Add(item);
        }
        _next = page.Next;
        MoreButton.IsVisible = _next != null;
        ListEmpty.IsVisible = _entries.Count == 0;
        ListTitle.Text = (node is null or { Key: "all" } ? ViewTitle.Text : node.Title)
            + (FeedTree.SelectedItems.Count > 1 ? $" 외 {FeedTree.SelectedItems.Count - 1}개 선택" : "");
        RefreshCategories();
    }

    /// What a tree node lists: a folder, or for the view's "전체" / "Starred" rows the view's top folder (Articles = all minus Pictures/Videos).
    (string? Category, IReadOnlyList<string>? Exclude) Scope(FeedNode? node) => node switch
    {
        { Group: { } g } => (g, null),
        { FeedId: not null } => (null, null),
        _ => _view switch
        {
            "pictures" => (FeedNode.Pictures, null),
            "videos" => (FeedNode.Videos, null),
            "finance" => (FeedNode.Finance, null),
            "sns" => (FeedNode.Sns, null),
            "articles" => (null, MediaTops),
            _ => (null, null),
        },
    };

    static readonly Dictionary<string, string> ViewNames = new() { ["all"] = "전체", ["articles"] = "Articles", ["pictures"] = "Pictures", ["videos"] = "Videos", ["finance"] = "Finance", ["sns"] = "SNS" };

    void UpdateViewBar(List<Feed> feeds)
    {
        int Unread(string v) => feeds.Where(f => v == "all" || FeedNode.ViewOf(f.Category) == v).Sum(f => f.Unread);
        foreach (var (v, button, count) in new[] { ("all", ViewAll, ViewAllCount), ("articles", ViewArticles, ViewArticlesCount),
                     ("pictures", ViewPictures, ViewPicturesCount), ("videos", ViewVideos, ViewVideosCount), ("finance", ViewFinance, ViewFinanceCount), ("sns", ViewSns, ViewSnsCount) })
        {
            button.Classes.Set("selected", v == _view);
            var n = Unread(v);
            count.Text = n == 0 ? "" : n > 999 ? "999+" : n.ToString();
        }
        ViewTitle.Text = ViewNames[_view];
    }

    async void OnViewClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string v } || v == _view) return;
        _view = v;
        _settings = _settings with { View = v };
        SaveSettings();
        await Run(async () =>
        {
            await LoadFeeds();
            FeedTree.SelectedItem = _feedRoots[0];
            await LoadEntries(reset: true);
        });
    }

    /// Pictures: the entry column takes the reader's space and shows image cards; double-click opens the link.
    void SetGridMode(bool on)
    {
        if (GridMode == on) return;
        EntryList.Classes.Set("grid", on);
        MainGrid.ColumnDefinitions[2].Width = on ? new GridLength(1, GridUnitType.Star) : new GridLength(ListWidth);
        MainGrid.ColumnDefinitions[4].Width = on ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        ReaderSplitter.IsVisible = ReaderPane.IsVisible = !on;
    }

    async void OnFeedSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (!_suppressFeedSelection) await Run(() => LoadEntries(reset: true));
    }

    async void OnFilterChanged(object? sender, RoutedEventArgs e) => await Run(() => LoadEntries(reset: true));

    bool _oldestFirst = true; // default: oldest first

    async void OnSortClicked(object? sender, RoutedEventArgs e)
    {
        _oldestFirst = !_oldestFirst;
        SortButton.Content = _oldestFirst ? "↑ 오래된순" : "↓ 최신순";
        await Run(() => LoadEntries(reset: true));
    }

    async void OnMore(object? sender, RoutedEventArgs e) => await Run(() => LoadEntries(reset: false));

    async void OnMarketOptionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (MarketsPage?.IsVisible == true) await LoadEntries(true);
    }

    void OnFeedMenuOpening(object? sender, CancelEventArgs e)
    {
        var n = SelectedNode;
        var movable = n is { IsGroup: true } || n is { FeedId: not null, IsKeyword: false };
        ToPicturesItem.IsVisible = movable && !n!.IsPictures && n.Group != FeedNode.Videos;
        ToVideosItem.IsVisible = movable && !n!.IsVideos && n.Group != FeedNode.Pictures;
        // The Pictures/Videos folders themselves stay; their subfolders and feeds can leave.
        FromPicturesItem.IsVisible = movable && n!.IsMedia && n.Group is not (FeedNode.Pictures or FeedNode.Videos);
        RenameGroupItem.IsVisible = n is { IsGroup: true };
        ChangeCategoryItem.IsVisible = n is { FeedId: not null, IsKeyword: false };
    }

    /// Moves the selected folder or feed under (or out of) Pictures, which switches it to the picture grid.
    async void OnMoveToPictures(object? sender, RoutedEventArgs e) => await MoveNode(c => Under(FeedNode.Pictures, c));

    async void OnMoveToVideos(object? sender, RoutedEventArgs e) => await MoveNode(c => Under(FeedNode.Videos, c));

    async void OnMoveFromPictures(object? sender, RoutedEventArgs e) => await MoveNode(FeedNode.WithoutView);

    /// "space" or "Pictures/space" → "Videos/space": swaps the view folder, keeps the rest of the path.
    static string Under(string top, string category) => FeedNode.WithoutView(category) is { Length: > 0 } rest ? top + "/" + rest : top;

    async Task MoveNode(Func<string, string> to)
    {
        if (_api == null || SelectedNode is not { } n) return;
        await Run(async () =>
        {
            if (n.Group is { } g) await _api.RenameCategory(g, to(g));
            else if (n.FeedId is { } id) await _api.SetCategory(id, to(n.Category));
            await ReloadAfterMove(n);
        }, "옮겼습니다.");
    }

    async void OnRenameGroup(object? sender, RoutedEventArgs e)
    {
        if (_api == null || SelectedNode is not { Group: { } g } n) return;
        var name = await Prompt("그룹 경로 (예: Pictures/space)", g);
        if (name == null || name.Trim() == g) return;
        await Run(async () =>
        {
            await _api.RenameCategory(g, name);
            await ReloadAfterMove(n);
        }, "이름을 바꿨습니다.");
    }

    async void OnChangeCategory(object? sender, RoutedEventArgs e)
    {
        if (_api == null || SelectedNode is not { FeedId: { } id } n) return;
        var cat = await Prompt("이 피드의 그룹 (비우면 그룹 없음, 하위 그룹은 a/b)", n.Category);
        if (cat == null) return;
        await Run(async () =>
        {
            await _api.SetCategory(id, cat);
            await ReloadAfterMove(n);
        }, "옮겼습니다.");
    }

    async Task ReloadAfterMove(FeedNode moved)
    {
        await LoadFeeds();
        // A moved folder has a new key; fall back to "전체" rather than a stale selection.
        if (moved.IsGroup) FeedTree.SelectedItem = _feedRoots[0];
        await LoadEntries(reset: true);
    }

    /// Small text prompt anchored to the feed tree; null when dismissed.
    Task<string?> Prompt(string title, string initial)
    {
        var tcs = new TaskCompletionSource<string?>();
        var box = new TextBox { Text = initial, Width = 320 };
        var ok = new Button { Content = "확인", IsDefault = true, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, Classes = { "primary" } };
        var fly = new Flyout
        {
            Placement = PlacementMode.Pointer,
            Content = new StackPanel { Spacing = 8, Margin = new Thickness(4), Children = { new TextBlock { Text = title }, box, ok } },
        };
        ok.Click += (_, _) => { tcs.TrySetResult(box.Text ?? ""); fly.Hide(); };
        fly.Closed += (_, _) => tcs.TrySetResult(null);
        fly.Opened += (_, _) => { box.Focus(); box.SelectAll(); };
        fly.ShowAt(FeedTree, showAtPointer: true);
        return tcs.Task;
    }
}
