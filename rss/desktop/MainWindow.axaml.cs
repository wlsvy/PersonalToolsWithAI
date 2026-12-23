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

public partial class MainWindow : Window
{
    /// Scene = "auto" (follow weather), "off" (OS acrylic/mica) or a Scene name (fixed, for preview).
    /// Browser = "default" | "edge" | "chrome"; BrowserProfile = profile folder name ("Profile 1"), "" = browser's last used.
    /// ServerUrl/Token = the active profile's connection. Profiles: named server + token pairs (one server per profile).
    sealed record Settings(string ServerUrl, string Token, string City = "Seoul", string Scene = "auto",
        string Browser = "default", string BrowserProfile = "", string View = "all",
        List<Profile>? Profiles = null, string ActiveProfile = DefaultProfile,
        bool Categorize = false, CategoryWeights? Weights = null,
        PanelFont? FeedFont = null, PanelFont? ListFont = null, PanelFont? BodyFont = null,
        string Agent = Summarizer.ClaudeAgent);

    sealed record Profile(string Name, string ServerUrl, string Token);

    const string DefaultProfile = "기본";

    static readonly string[] SceneModes = ["auto", "off", .. Enum.GetNames<Scene>()];

    // ponytail: token stored in plain JSON under AppData, same trust level as the web app's localStorage.
    static readonly string SettingsPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "rss-desktop", "settings.json");

    ApiClient? _api;
    readonly ObservableCollection<EntryItem> _entries = [];
    Dictionary<long, string> _feedTitles = [];
    string? _next;
    EntryItem? _current;
    bool _suppressFeedSelection;
    List<FeedNode> _feedRoots = [];
    /// "all" | "articles" | "pictures" | "videos" | "finance" | "sns" — filters the tree by top-level folder.
    string _view = "all";
    /// Top folders with their own view; Articles' "전체" is everything else.
    static readonly string[] MediaTops = [FeedNode.Pictures, FeedNode.Videos, FeedNode.Finance, FeedNode.Sns];
    Dictionary<long, string> _feedIcons = [];
    Settings _settings;
    bool _backgroundReady;
    readonly DispatcherTimer _weatherTimer = new() { Interval = TimeSpan.FromMinutes(30) };

    public MainWindow()
    {
        InitializeComponent();
        EntryList.ItemsSource = _entries;
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
        InitLookup();
        BodyScroll.ScrollChanged += (_, _) => EndHop(); // labels would drift; also fires when another entry loads
        var s = _settings = LoadSettings();
        // First run with profiles: the current connection becomes "기본", plus a ready-made "work" profile on 8081
        // (server: RSS_PROFILE=work RSS_ADDR=127.0.0.1:8081).
        if (s.Profiles is not { Count: > 0 })
            s = _settings = s with { Profiles = [new(DefaultProfile, s.ServerUrl, s.Token), new("work", "http://127.0.0.1:8081", s.Token)] };
        FillServerProfiles(s.ActiveProfile);
        UrlBox.Text = s.ServerUrl;
        TokenBox.Text = s.Token;
        if (s.ServerUrl != "" && s.Token != "") Opened += (_, _) => OnConnect(null, new RoutedEventArgs());
        else Status.Text = "오른쪽 위 ⚙에서 서버에 연결하세요.";

        CityBox.Text = s.City;
        SceneBox.ItemsSource = SceneModes.Select(m => m switch
        {
            "auto" => "날씨 따라 (자동)",
            "off" => "끄기 (시스템 아크릴)",
            _ => SceneLook.Of(Enum.Parse<Scene>(m)).Label + " (고정)",
        }).ToList();
        SceneBox.SelectedIndex = Math.Max(0, Array.IndexOf(SceneModes, s.Scene));
        BrowserBox.ItemsSource = Browsers.Kinds.Select(Browsers.Label).ToList();
        BrowserBox.SelectedIndex = Math.Max(0, Array.IndexOf(Browsers.Kinds, s.Browser));
        Summarizer.Agent = Summarizer.Agents.Contains(s.Agent) ? s.Agent : Summarizer.ClaudeAgent;
        AgentBox.ItemsSource = Summarizer.Agents.Select(a => a == Summarizer.AntigravityAgent ? "Antigravity (도구를 끌 수 없음)" : Summarizer.Label(a)).ToList();
        AgentBox.SelectedIndex = Array.IndexOf(Summarizer.Agents, Summarizer.Agent);
        FillProfiles();
        _view = s.View;
        InitCategories();
        ApplyFonts();
        _backgroundReady = true;
        _weatherTimer.Tick += async (_, _) => await ApplyBackground();
        _weatherTimer.Start();
        _ = ApplyBackground();
        Summarizer.Prune(TimeSpan.FromDays(5));
    }

    /// The tree allows several rows (Ctrl/Cmd/Shift-click) for 모두 읽음; the list and the menu act on the first.
    FeedNode? SelectedNode => FeedTree.SelectedItem as FeedNode;
    List<FeedNode> SelectedNodes => FeedTree.SelectedItems?.OfType<FeedNode>().ToList() ?? [];
    bool GridMode => EntryList.Classes.Contains("grid");

    /// Runs an action and shows its error in the status bar instead of crashing.
    async Task Run(Func<Task> action, string? done = null)
    {
        try
        {
            Status.Text = "…";
            ToolTip.SetTip(Status, null);
            await action();
            Status.Text = done ?? "";
        }
        catch (Exception e)
        {
            Status.Text = "오류: " + e.Message;
            ToolTip.SetTip(Status, e.ToString()); // type + stack, for errors whose message alone doesn't say where
        }
    }

    async Task CopyText(string? text, string what)
    {
        if (string.IsNullOrEmpty(text) || Clipboard is not { } cb)
        {
            Status.Text = $"복사할 {what}이 없습니다.";
            return;
        }
        await cb.SetTextAsync(text);
        Status.Text = $"{what}을 복사했습니다.";
    }

    List<EntryItem> SelectedEntries => EntryList.SelectedItems?.OfType<EntryItem>().ToList() ?? [];

    async Task SetRead(List<EntryItem> items, bool read)
    {
        var changed = items.Where(i => i.Read != read).ToList();
        if (_api == null || changed.Count == 0) return;
        foreach (var i in changed)
        {
            await _api.Patch(i.Dto.Id, read: read);
            i.Read = read;
            TrackRead(i, read);
        }
        await LoadFeeds();
    }

    void OnEntryMenuOpening(object? sender, CancelEventArgs e)
    {
        var items = SelectedEntries;
        if (items.Count == 0) { e.Cancel = true; return; }
        var n = items.Count > 1 ? $" ({items.Count}개)" : "";
        OpenSelectedItem.Header = "↗ 링크 열기" + n;
        StarSelectedItem.Header = (items.All(i => i.Starred) ? "★ 즐겨찾기 해제" : "☆ 즐겨찾기") + n;
    }

    async void OnOpenSelected(object? sender, RoutedEventArgs e)
    {
        var items = SelectedEntries.Where(i => Uri.TryCreate(i.Dto.Url, UriKind.Absolute, out _)).ToList();
        await Run(async () =>
        {
            foreach (var i in items) await OpenLink(new Uri(i.Dto.Url));
            await SetRead(items, true);
        }, $"{items.Count}개를 열었습니다.");
    }

    async void OnCopyLinks(object? sender, RoutedEventArgs e) => await CopyLinks(SelectedEntries);

    async void OnCopyLink(object? sender, RoutedEventArgs e)
    {
        if (_current is { } item) await CopyLinks([item]);
    }

    async void OnCopyMarkdownLink(object? sender, RoutedEventArgs e)
    {
        if (_current is { Dto.Url: not "" } i)
            await CopyText($"[{i.Dto.Title.Replace("[", @"\[").Replace("]", @"\]")}]({i.Dto.Url})", "마크다운 링크");
    }

    async Task CopyLinks(List<EntryItem> items)
    {
        var urls = items.Select(i => i.Dto.Url).Where(u => u != "").ToList();
        if (Clipboard is { } cb && urls.Count > 0)
            await Run(() => cb.SetTextAsync(string.Join(Environment.NewLine, urls)), urls.Count > 1 ? $"링크 {urls.Count}개를 복사했습니다." : "링크를 복사했습니다.");
    }

    async void OnEntryDoubleTapped(object? sender, TappedEventArgs e)
    {
        if ((e.Source as StyledElement)?.DataContext is EntryItem { Dto.Url: var url } item && Uri.TryCreate(url, UriKind.Absolute, out var uri))
            await Run(async () =>
            {
                await OpenLink(uri);
                await SetRead([item], true);
            });
    }

    async void OnMarkSelectedRead(object? sender, RoutedEventArgs e) => await Run(() => SetRead(SelectedEntries, true));

    async void OnMarkSelectedUnread(object? sender, RoutedEventArgs e) => await Run(() => SetRead(SelectedEntries, false));

    async void OnStarSelected(object? sender, RoutedEventArgs e)
    {
        var items = SelectedEntries;
        if (_api == null || items.Count == 0) return;
        var star = !items.All(i => i.Starred);
        await Run(async () =>
        {
            foreach (var i in items.Where(i => i.Starred != star))
            {
                await _api.Patch(i.Dto.Id, starred: star);
                i.Starred = star;
            }
            UpdateStarButton();
        });
    }

    void MoveSelection(int delta)
    {
        if (_entries.Count == 0) return;
        EntryList.SelectedIndex = Math.Clamp(EntryList.SelectedIndex < 0 ? 0 : EntryList.SelectedIndex + delta, 0, _entries.Count - 1);
        EntryList.ScrollIntoView(EntryList.SelectedIndex);
        EntryList.ContainerFromIndex(EntryList.SelectedIndex)?.Focus();
    }

    /// j/k: scroll the reader body; with no reader showing (grid mode, nothing open) they move the selection instead.
    void ScrollBody(int dir)
    {
        if (!Reader.IsVisible || GridMode) { MoveSelection(dir); return; }
        BodyScroll.Offset = BodyScroll.Offset.WithY(Math.Clamp(BodyScroll.Offset.Y + dir * 60, 0, Math.Max(0, BodyScroll.Extent.Height - BodyScroll.Viewport.Height)));
    }

    void UpdateStarButton() => StarButton.Content = _current?.Starred == true ? "★ 즐겨찾기 해제" : "☆ 즐겨찾기";

    async void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (_current is { Dto.Url: var url } && Uri.TryCreate(url, UriKind.Absolute, out var uri))
            await Run(() => OpenLink(uri));
    }

    async void OnStar(object? sender, RoutedEventArgs e)
    {
        if (_api == null || _current is not { } item) return;
        await Run(async () =>
        {
            await _api.Patch(item.Dto.Id, starred: !item.Starred);
            item.Starred = !item.Starred;
            UpdateStarButton();
        });
    }

    async void OnMarkUnread(object? sender, RoutedEventArgs e)
    {
        if (_api == null || _current is not { } item) return;
        await Run(() => SetRead([item], false));
    }

    async void OnReadAll(object? sender, RoutedEventArgs e)
    {
        // Starred's scope is the whole view, and Finance's "전체" is the market dashboard: "모두 읽음" there would mark everything read.
        var nodes = SelectedNodes.Where(n => !n.IsStarred && !(_view == "finance" && n.Key == "all")).ToList();
        if (_api == null || nodes.Count == 0) return;
        await Run(async () =>
        {
            foreach (var node in nodes)
                if (node.IsKeyword)
                {
                    // Keyword row: only its unread entries matching the group.
                    var ids = (await KeywordPage(node, unread: true)).Entries.Select(e => e.Id).ToList();
                    await Task.WhenAll(ids.Select(id => _api.Patch(id, read: true)));
                    _readSinceScan.UnionWith(ids);
                }
                else
                {
                    var (category, exclude) = Scope(node);
                    await _api.ReadAll(node.FeedId, category, exclude);
                    _keywordHits = null;
                }
            await LoadFeeds();
            await LoadEntries(reset: true);
        }, nodes.Count > 1 ? $"{nodes.Count}개를 모두 읽음으로 표시했습니다." : null);
    }

    async void OnRefresh(object? sender, RoutedEventArgs e)
    {
        if (_api == null) return;
        await Run(async () =>
        {
            _keywordHits = null;
            if (SelectedNode is { FeedId: { } id })
            {
                var fd = await _api.RefreshFeed(id);
                if (fd.Error != "") throw new ApiException(fd.Error);
            }
            else if (SelectedNode is { IsGroup: true } g)
            {
                await Task.WhenAll(g.Descendants().Where(n => n.FeedId != null).Select(n => _api.RefreshFeed(n.FeedId!.Value)));
            }
            await LoadFeeds();
            await LoadEntries(reset: true);
        });
    }
}
