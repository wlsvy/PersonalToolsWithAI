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
        List<Profile>? Profiles = null, string ActiveProfile = DefaultProfile);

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
    /// "all" | "articles" | "pictures" | "videos" | "finance" — filters the tree by top-level folder.
    string _view = "all";
    /// Top folders with their own view; Articles' "전체" is everything else.
    static readonly string[] MediaTops = [FeedNode.Pictures, FeedNode.Videos, FeedNode.Finance];
    Dictionary<long, string> _feedIcons = [];
    Settings _settings;
    bool _backgroundReady;
    readonly DispatcherTimer _weatherTimer = new() { Interval = TimeSpan.FromMinutes(30) };

    public MainWindow()
    {
        InitializeComponent();
        EntryList.ItemsSource = _entries;
        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);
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
        FillProfiles();
        _view = s.View;
        _backgroundReady = true;
        _weatherTimer.Tick += async (_, _) => await ApplyBackground();
        _weatherTimer.Start();
        _ = ApplyBackground();
        Summarizer.Prune(TimeSpan.FromDays(5));
    }

    void SaveSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(_settings));
    }

    /// Weather scene behind translucent panels, or the OS acrylic/mica when turned off.
    async Task ApplyBackground()
    {
        if (_settings.Scene == "off")
        {
            Backdrop.IsVisible = false;
            foreach (var key in new[] { "Accent", "AccentSoft", "AccentInk" }) Resources.Remove(key);
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur];
            PlainLayer.IsVisible = ActualTransparencyLevel == WindowTransparencyLevel.None;
            WeatherChip.IsVisible = false;
            AiGlow.Background = null;
            return;
        }

        var scene = Backdrop.Scene;
        if (_settings.Scene == "auto")
        {
            try
            {
                var w = await WeatherService.Fetch(_settings.City);
                scene = w.Scene;
                WeatherLabel.Text = $"{SceneLook.Of(w.Scene).Icon}  {w.Place} · {SceneLook.Of(w.Scene).Label} · {w.Temperature:0}°";
                ToolTip.SetTip(WeatherChip, null);
            }
            catch (Exception e)
            {
                WeatherLabel.Text = "날씨를 가져오지 못했습니다";
                ToolTip.SetTip(WeatherChip, e.Message);
            }
        }
        else
        {
            scene = Enum.Parse<Scene>(_settings.Scene);
            WeatherLabel.Text = $"{SceneLook.Of(scene).Icon}  {SceneLook.Of(scene).Label} (고정)";
        }

        var look = SceneLook.Of(scene);
        TransparencyLevelHint = [];
        PlainLayer.IsVisible = true;
        Backdrop.Scene = scene;
        Backdrop.IsVisible = true;
        Application.Current!.RequestedThemeVariant = look.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Resources["Accent"] = new SolidColorBrush(look.Accent);
        Resources["AccentSoft"] = new SolidColorBrush(look.AccentSoft);
        Resources["AccentInk"] = new SolidColorBrush(look.AccentInk);
        WeatherChip.Background = Acrylic(look);
        AiGlow.Background = Acrylic(look); // Claude panel's turning layer (Border.glow)
        WeatherChip.BorderBrush = new SolidColorBrush(WithAlpha(look.Accent, 0x66));
        WeatherLabel.Foreground = new SolidColorBrush(look.AccentInk);
        WeatherChip.IsVisible = true;
    }

    static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    /// Acrylic style: accent tint fading into the soft accent, like frosted glass.
    static LinearGradientBrush Acrylic(SceneLook look) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(WithAlpha(look.Accent, 0x48), 0), new GradientStop(WithAlpha(look.AccentSoft, 0xB0), 1) },
    };

    /// Grows the turning gradient layer to a square of the panel's diagonal (negative margins), so no corner shows through.
    void OnAiPanelSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var (w, h) = (e.NewSize.Width, e.NewSize.Height);
        var d = Math.Sqrt(w * w + h * h);
        AiGlow.Margin = new Thickness(-(d - w) / 2, -(d - h) / 2);
    }

    async void OnSceneChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_backgroundReady || SceneBox.SelectedIndex < 0) return;
        _settings = _settings with { Scene = SceneModes[SceneBox.SelectedIndex] };
        SaveSettings();
        await ApplyBackground();
    }

    /// Opens a link in the browser/profile chosen in settings, or the OS default browser.
    async Task OpenLink(Uri uri)
    {
        if (!Browsers.TryOpen(_settings.Browser, _settings.BrowserProfile, uri)) await Launcher.LaunchUriAsync(uri);
    }

    void FillProfiles()
    {
        var profiles = Browsers.Profiles(_settings.Browser);
        ProfilePanel.IsVisible = _settings.Browser != "default";
        ProfileBox.ItemsSource = profiles;
        ProfileBox.SelectedItem = profiles.FirstOrDefault(p => p.Dir == _settings.BrowserProfile);
    }

    void OnBrowserChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_backgroundReady || BrowserBox.SelectedIndex < 0) return;
        var kind = Browsers.Kinds[BrowserBox.SelectedIndex];
        if (kind == _settings.Browser) return;
        // Profile folders differ per browser, so switching browsers clears the profile.
        _settings = _settings with { Browser = kind, BrowserProfile = "" };
        SaveSettings();
        FillProfiles();
    }

    void OnProfileChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_backgroundReady || ProfileBox.SelectedItem is not BrowserProfile p || p.Dir == _settings.BrowserProfile) return;
        _settings = _settings with { BrowserProfile = p.Dir };
        SaveSettings();
    }

    async void OnCityChanged(object? sender, RoutedEventArgs e)
    {
        var city = (CityBox.Text ?? "").Trim();
        if (city == "" || city == _settings.City) return;
        _settings = _settings with { City = city };
        SaveSettings();
        await ApplyBackground();
    }

    static Settings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath))!;
        }
        catch (Exception) { }
        return new Settings(Environment.GetEnvironmentVariable("RSS_URL") ?? "http://127.0.0.1:8080",
            Environment.GetEnvironmentVariable("RSS_TOKEN") ?? "");
    }

    FeedNode? SelectedNode => FeedTree.SelectedItem as FeedNode;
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

    void FillServerProfiles(string active)
    {
        var names = _settings.Profiles!.Select(p => p.Name).ToList();
        ServerProfileBox.ItemsSource = names;
        ServerProfileBox.SelectedIndex = Math.Max(0, names.IndexOf(active));
    }

    /// Connects to the profile picked in the box (its saved address and token).
    void OnSwitchProfile(object? sender, RoutedEventArgs e)
    {
        if (_settings.Profiles!.FirstOrDefault(p => p.Name == ServerProfileBox.SelectedItem as string) is not { } p) return;
        _settings = _settings with { ActiveProfile = p.Name };
        UrlBox.Text = p.ServerUrl;
        TokenBox.Text = p.Token;
        OnConnect(null, e);
    }

    /// New profile from the name box and the address/token fields below it; switch to it with 프로필 변경.
    void OnAddProfile(object? sender, RoutedEventArgs e)
    {
        var name = (NewProfileBox.Text ?? "").Trim();
        if (name == "" || _settings.Profiles!.Any(p => p.Name == name))
        {
            Status.Text = name == "" ? "새 프로필 이름을 입력하세요." : $"'{name}' 프로필이 이미 있습니다.";
            return;
        }
        _settings = _settings with { Profiles = [.. _settings.Profiles!, new(name, (UrlBox.Text ?? "").Trim(), (TokenBox.Text ?? "").Trim())] };
        SaveSettings();
        NewProfileBox.Text = "";
        FillServerProfiles(name);
        Status.Text = $"'{name}' 프로필을 만들었습니다. 프로필 변경을 누르면 연결합니다.";
    }

    async void OnConnect(object? sender, RoutedEventArgs e) => await Run(async () =>
    {
        var (url, token) = ((UrlBox.Text ?? "").Trim(), (TokenBox.Text ?? "").Trim());
        // The active profile remembers whatever address/token it last connected with.
        var s = _settings = _settings with
        {
            ServerUrl = url, Token = token,
            Profiles = [.. _settings.Profiles!.Select(p => p.Name == _settings.ActiveProfile ? p with { ServerUrl = url, Token = token } : p)],
        };
        _api = new ApiClient(s.ServerUrl, s.Token);
        Summarizer.Profile = s.ActiveProfile == DefaultProfile ? "" : s.ActiveProfile;
        await LoadFeeds();
        SaveSettings();
        SettingsButton.Flyout?.Hide();
        ServerLabel.Text = s.ActiveProfile + " · " + (Uri.TryCreate(s.ServerUrl, UriKind.Absolute, out var u) ? u.Authority : s.ServerUrl);
        await LoadEntries(reset: true);
    }, "연결했습니다.");

    async Task LoadFeeds()
    {
        if (_api == null) throw new InvalidOperationException("먼저 연결하세요.");
        var feeds = await _api.Feeds();
        _feedTitles = feeds.ToDictionary(f => f.Id, f => f.Title == "" ? f.Url : f.Title);
        _feedIcons = feeds.ToDictionary(f => f.Id, FeedNode.IconUrl);
        var keep = SelectedNode?.Key ?? "all";
        var expanded = _feedRoots.SelectMany(n => n.Descendants().Prepend(n)).Where(n => n.IsExpanded).Select(n => n.Key).ToHashSet();
        UpdateViewBar(feeds);
        _feedRoots = FeedNode.Build([.. feeds.Where(f => _view == "all" || FeedNode.ViewOf(f.Category) == _view)], _feedTitles, expanded);
        _suppressFeedSelection = true;
        FeedTree.ItemsSource = _feedRoots;
        FeedTree.SelectedItem = _feedRoots.SelectMany(n => n.Descendants().Prepend(n)).FirstOrDefault(n => n.Key == keep) ?? _feedRoots[0];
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
        var page = await _api.Entries(node?.FeedId, category, exclude, UnreadOnly.IsChecked == true && !starred, reset ? null : _next,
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
        ListTitle.Text = node is null or { Key: "all" } ? ViewTitle.Text : node.Title;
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
            "articles" => (null, MediaTops),
            _ => (null, null),
        },
    };

    static readonly Dictionary<string, string> ViewNames = new() { ["all"] = "전체", ["articles"] = "Articles", ["pictures"] = "Pictures", ["videos"] = "Videos", ["finance"] = "Finance" };

    void UpdateViewBar(List<Feed> feeds)
    {
        int Unread(string v) => feeds.Where(f => v == "all" || FeedNode.ViewOf(f.Category) == v).Sum(f => f.Unread);
        foreach (var (v, button, count) in new[] { ("all", ViewAll, ViewAllCount), ("articles", ViewArticles, ViewArticlesCount),
                     ("pictures", ViewPictures, ViewPicturesCount), ("videos", ViewVideos, ViewVideosCount), ("finance", ViewFinance, ViewFinanceCount) })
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
        MainGrid.ColumnDefinitions[2].Width = on ? new GridLength(1, GridUnitType.Star) : new GridLength(420);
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

    async void OnEntrySelected(object? sender, SelectionChangedEventArgs e)
    {
        // Show the item just clicked; Ctrl/Shift-clicks that only remove items keep the reader as is.
        if (_api == null || e.AddedItems.Count == 0 || e.AddedItems[e.AddedItems.Count - 1] is not EntryItem item) return;
        await Run(async () =>
        {
            if (GridMode)
            {
                if (SelectedEntries.Count == 1) await SetRead([item], true);
                return;
            }
            var full = await _api.Entry(item.Dto.Id);
            _current = item;
            EntryFeed.Text = item.FeedTitle.ToUpperInvariant();
            EntryTitle.Text = item.Title;
            EntryMeta.Text = string.Join(" · ", new[] { full.Author, item.Meta.Split(" · ")[^1] }.Where(s => s != ""));
            var site = Sites.For(full);
            var body = site?.IgnoreFeedBody == true ? "" : Html.ToText(full.Content ?? "");
            EntryBody.Text = _readerText = body;
            ShowComments(site?.Comments != null);
            // Representative image above the text, decoded larger than the list thumbnail.
            EntryImage.Source = null;
            EntryImage.IsVisible = item.Dto.Image != "";
            if (item.Dto.Image != "")
            {
                var bmp = await Thumbs.Get(item.Dto.Image, 1400);
                if (_current == item) EntryImage.Source = bmp;
            }
            OpenButton.IsEnabled = CopyButton.IsEnabled = full.Url != "";
            UpdateStarButton();
            ReaderEmpty.IsVisible = false;
            Reader.IsVisible = true;
            BodyScroll.Offset = default;
            CommentsScroll.Offset = default;
            // Picking several (to open them together) shouldn't mark each one read on the way.
            if (SelectedEntries.Count == 1) await SetRead([item], true);
            ShowCachedAi(item);
            await Task.WhenAll(AppendArticle(item, full, site, body), LoadComments(item, full, site));
        });
    }

    // Feed bodies shorter than this (text chars) get the linked page's text below them (folo.nvim thin_chars).
    const int ThinChars = 200;
    /// Reader text (feed body + fetched article) handed to the summary.
    string _readerText = "";

    async Task AppendArticle(EntryItem item, EntryDto full, SiteOverride? site, string body)
    {
        if (body.Length >= ThinChars || full.Url == "" || site?.NoArticle?.Invoke(full) == true)
        {
            if (body == "" && item.Dto.Image == "" && site?.Comments == null) EntryBody.Text = "(본문 없음 — 링크 열기로 확인하세요)";
            return;
        }
        EntryBody.Text = Join(body, "원문을 불러오는 중…");
        string article;
        try { article = Html.ToText(await _api!.Article(item.Dto.Id)); }
        catch (Exception e) { article = "(원문을 가져오지 못했습니다: " + e.Message + ")"; }
        if (_current != item) return;
        _readerText = Join(body, article == "" ? "(원문에서 본문을 찾지 못했습니다)" : article);
        EntryBody.Text = _readerText;
    }

    static string Join(string a, string b) => a == "" ? b : a + "\n\n" + b;

    void ShowComments(bool on)
    {
        BodyView.RowDefinitions[2].Height = on ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        CommentsSplitter.IsVisible = CommentsScroll.IsVisible = on;
        CommentsText.Text = "";
    }

    async Task LoadComments(EntryItem item, EntryDto full, SiteOverride? site)
    {
        if (site?.Comments == null) return;
        CommentsTitle.Text = site.Name.ToUpperInvariant() + " 댓글";
        CommentsText.Text = "댓글을 불러오는 중…";
        string text;
        try { text = await site.Comments(full); }
        catch (Exception e) { text = "(댓글을 가져오지 못했습니다: " + e.Message + ")"; }
        if (_current == item) CommentsText.Text = text;
    }

    async void OnMarketOptionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (MarketsPage?.IsVisible == true) await LoadEntries(true);
    }

    /// Claude panel on the right of the article: summary and translation. Opened by S / t, closed by Esc.
    // Width the user dragged the panel to; kept across S / t and Esc for this session.
    double _aiWidth = 380;

    void ShowAiPanel(bool on)
    {
        var col = ReaderSplit.ColumnDefinitions[2];
        if (SummaryView.IsVisible && col.ActualWidth > 0) _aiWidth = col.ActualWidth;
        col.Width = on ? new GridLength(_aiWidth) : new GridLength(0);
        SummarySplitter.IsVisible = SummaryView.IsVisible = on;
    }

    readonly Dictionary<string, EntryItem> _aiRunning = [];

    static string Working(string kind) =>
        kind == Summarizer.Summary ? "Claude가 요약하는 중… (보통 10~30초)" : "Claude가 번역하는 중… (글이 길면 몇 분 걸립니다)";

    void SetAiText(string kind, string text)
    {
        var (block, section, spinner) = kind == Summarizer.Summary
            ? (SummaryText, SummarySection, SummarySpinner) : (TranslationText, TranslationSection, TranslationSpinner);
        block.Text = text;
        section.IsVisible = text != "";
        spinner.IsVisible = text == Working(kind);
    }

    /// Fills the panel for a newly shown entry from saved results; switching entries never starts claude by itself.
    void ShowCachedAi(EntryItem item)
    {
        foreach (var kind in Summarizer.Kinds)
            SetAiText(kind, Summarizer.Cached(item.Dto.Id, kind) ?? (_aiRunning.GetValueOrDefault(kind) == item ? Working(kind) : ""));
    }

    async Task RunAi(string kind)
    {
        if (_current is not { } item) return;
        ShowAiPanel(true);
        if (_aiRunning.GetValueOrDefault(kind) == item) return;
        if (Summarizer.Cached(item.Dto.Id, kind) is { } cached)
        {
            SetAiText(kind, cached);
            return;
        }
        _aiRunning[kind] = item;
        SetAiText(kind, Working(kind));
        try
        {
            // ponytail: markdown shown as plain text; render it if headings/bold get noisy.
            var text = await Summarizer.Run(kind, item.Dto.Id, item.Dto.Url, $"# {item.Title}\n\n{item.Dto.Url}\n\n{_readerText}");
            if (_current == item) SetAiText(kind, text);
        }
        catch (Exception ex)
        {
            if (_current == item) SetAiText(kind, (kind == Summarizer.Summary ? "요약" : "번역") + "하지 못했습니다: " + ex.Message);
        }
        finally
        {
            if (_aiRunning.GetValueOrDefault(kind) == item) _aiRunning.Remove(kind);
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

    // Same keys as the rss_sample nvim plugin (keymaps.entries), plus vim-style j/k/y.
    const string ShortcutHelp = "s 즐겨찾기 · m 읽음 전환 · gx 링크 열기 · j/k 아래/위 · ]p 더 보기 · r 새로고침 · S 요약 · t 번역 · "
        + "yy 링크 · ym 마크다운 링크 · yb 본문 · ys 요약문 · yt 번역문 복사 · f 문장 골라 선택 · Esc 요약 칸 닫기 · ? 도움말";
    string? _keyPrefix;

    // hop: label, sentence range in EntryBody.Text, the label's mark on HopLayer. null = not hopping.
    List<(string Label, int Start, int Length, Border Mark)>? _hop;
    string _hopTyped = "";

    void StartHop()
    {
        if (!Reader.IsVisible || EntryBody.TextLayout is not { } layout) return;
        var height = BodyScroll.Bounds.Height;
        var visible = Hop.Sentences(EntryBody.Text ?? "")
            .Select(s => (s.Start, s.Length, At: EntryBody.TranslatePoint(layout.HitTestTextPosition(s.Start).TopLeft, BodyScroll)))
            .Where(t => t.At is { Y: >= 0 } p && p.Y < height)
            .ToList();
        if (visible.Count == 0) return;
        var labels = Hop.Labels(visible.Count);
        _hop = visible.Select((t, i) =>
        {
            var mark = new Border
            {
                Background = new SolidColorBrush(Color.Parse("#FDE047")),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(3, 0),
                Child = new TextBlock { Text = labels[i].ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Brushes.Black },
            };
            Canvas.SetLeft(mark, Math.Max(0, t.At!.Value.X - 2));
            Canvas.SetTop(mark, Math.Max(0, t.At!.Value.Y - 2));
            HopLayer.Children.Add(mark);
            return (labels[i], t.Start, t.Length, mark);
        }).ToList();
        _hopTyped = "";
    }

    void EndHop()
    {
        _hop = null;
        HopLayer.Children.Clear();
    }

    /// Keys while hopping: A–Z by physical key (works with the Korean IME on), Backspace, Esc cancels.
    void HopKey(KeyEventArgs e)
    {
        if (e.Key is >= Key.A and <= Key.Z) _hopTyped += (char)('a' + (e.Key - Key.A));
        else if (e.Key == Key.Back && _hopTyped != "") _hopTyped = _hopTyped[..^1];
        else if (e.Key is Key.LeftShift or Key.RightShift) return;
        else { EndHop(); return; }
        var hop = _hop!;
        if (hop.FirstOrDefault(h => h.Label == _hopTyped) is { Mark: not null } hit)
        {
            EndHop();
            EntryBody.Focus();
            EntryBody.SelectionStart = hit.Start;
            EntryBody.SelectionEnd = hit.Start + hit.Length;
            _ = CopyText(EntryBody.Text!.Substring(hit.Start, hit.Length), "문장");
            return;
        }
        var any = false;
        foreach (var h in hop) any |= h.Mark.IsVisible = h.Label.StartsWith(_hopTyped, StringComparison.Ordinal);
        if (!any) EndHop();
    }

    /// Single-key shortcuts (and the two-key gx / ]p / y*), ignored while typing in a text box.
    async void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (_hop != null)
        {
            HopKey(e);
            e.Handled = true;
            return;
        }
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift) || FocusManager?.GetFocusedElement() is TextBox) return;
        if (e.Key == Key.Escape && SummaryView.IsVisible)
        {
            ShowAiPanel(false);
            e.Handled = true;
            return;
        }
        var key = _keyPrefix + e.KeySymbol;
        _keyPrefix = null;
        switch (key)
        {
            case "g" or "]" or "y":
                _keyPrefix = key;
                break;
            case "s": OnStarSelected(null, e); break;
            case "m":
                var items = SelectedEntries;
                if (items.Count > 0) await Run(() => SetRead(items, !items.All(i => i.Read)));
                break;
            case "gx": OnOpenSelected(null, e); break;
            case "yy": OnCopyLinks(null, e); break;
            case "ym": OnCopyMarkdownLink(null, e); break;
            case "yb": await CopyText(_current == null ? null : _readerText, "본문"); break;
            case "ys": await CopyText(_current == null ? null : Summarizer.Cached(_current.Dto.Id, Summarizer.Summary), "요약문"); break;
            case "yt": await CopyText(_current == null ? null : Summarizer.Cached(_current.Dto.Id, Summarizer.Translation), "번역문"); break;
            case "S": await RunAi(Summarizer.Summary); break;
            case "t": await RunAi(Summarizer.Translation); break;
            case "j": MoveSelection(1); break;
            case "k": MoveSelection(-1); break;
            case "]p" when MoreButton.IsVisible: OnMore(null, e); break;
            case "r": OnRefresh(null, e); break;
            case "f": StartHop(); break;
            case "?": Status.Text = ShortcutHelp; break;
            default: return;
        }
        e.Handled = true;
    }

    void MoveSelection(int delta)
    {
        if (_entries.Count == 0) return;
        EntryList.SelectedIndex = Math.Clamp(EntryList.SelectedIndex < 0 ? 0 : EntryList.SelectedIndex + delta, 0, _entries.Count - 1);
        EntryList.ScrollIntoView(EntryList.SelectedIndex);
        EntryList.ContainerFromIndex(EntryList.SelectedIndex)?.Focus();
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
        // Starred's scope is the whole view; "모두 읽음" there would mark everything read.
        if (_api == null || SelectedNode?.IsStarred == true || MarketsPage.IsVisible) return;
        await Run(async () =>
        {
            var (category, exclude) = Scope(SelectedNode);
            await _api.ReadAll(SelectedNode?.FeedId, category, exclude);
            await LoadFeeds();
            await LoadEntries(reset: true);
        });
    }

    async void OnRefresh(object? sender, RoutedEventArgs e)
    {
        if (_api == null) return;
        await Run(async () =>
        {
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

    void OnFeedMenuOpening(object? sender, CancelEventArgs e)
    {
        var n = SelectedNode;
        var movable = n is { IsGroup: true } || n is { FeedId: not null };
        ToPicturesItem.IsVisible = movable && !n!.IsPictures && n.Group != FeedNode.Videos;
        ToVideosItem.IsVisible = movable && !n!.IsVideos && n.Group != FeedNode.Pictures;
        // The Pictures/Videos folders themselves stay; their subfolders and feeds can leave.
        FromPicturesItem.IsVisible = movable && n!.IsMedia && n.Group is not (FeedNode.Pictures or FeedNode.Videos);
        RenameGroupItem.IsVisible = n is { IsGroup: true };
        ChangeCategoryItem.IsVisible = n is { FeedId: not null };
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

    // --- Feed management page ---

    List<FeedRow> _manageRows = [];
    List<FeedRow> ManageSelection => ManageList.SelectedItems?.OfType<FeedRow>().ToList() ?? [];

    async void OnOpenManage(object? sender, RoutedEventArgs e)
    {
        if (_api == null) { Status.Text = "먼저 연결하세요."; return; }
        await Run(LoadManage);
        MainGrid.IsVisible = false;
        ManagePage.IsVisible = true;
    }

    async void OnCloseManage(object? sender, RoutedEventArgs e)
    {
        ManagePage.IsVisible = false;
        MainGrid.IsVisible = true;
        await Run(async () =>
        {
            await LoadFeeds();
            await LoadEntries(reset: true);
        });
    }

    async Task LoadManage()
    {
        var feeds = await _api!.Feeds();
        _manageRows = [.. feeds.OrderBy(f => f.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.Title, StringComparer.OrdinalIgnoreCase)
            .Select(f => new FeedRow(f, f.Title == "" ? f.Url : f.Title))];
        FilterManage();
    }

    void FilterManage()
    {
        var q = (ManageSearch.Text ?? "").Trim();
        var rows = _manageRows.Where(r => r.Matches(q)).ToList();
        ManageList.ItemsSource = rows;
        var errors = _manageRows.Count(r => r.HasError);
        ManageCount.Text = $"{rows.Count} / {_manageRows.Count}개" + (errors > 0 ? $" · 오류 {errors}개" : "");
    }

    void OnManageSearch(object? sender, TextChangedEventArgs e) => FilterManage();

    void OnManageSelection(object? sender, SelectionChangedEventArgs e)
    {
        var rows = ManageSelection;
        ManageDeleteText.Text = rows.Count == 0 ? "삭제할 피드를 먼저 고르세요." : $"피드 {rows.Count}개와 그 글을 모두 삭제할까요? 되돌릴 수 없습니다.";
        if (rows.Count > 0) ManageGroupBox.Text = rows[0].Feed.Category;
    }

    async void OnManageCopy(object? sender, RoutedEventArgs e)
    {
        var urls = ManageSelection.Select(r => r.Url).ToList();
        if (Clipboard is { } cb && urls.Count > 0)
            await Run(() => cb.SetTextAsync(string.Join(Environment.NewLine, urls)), $"링크 {urls.Count}개를 복사했습니다.");
    }

    async void OnManageRefresh(object? sender, RoutedEventArgs e)
    {
        var rows = ManageSelection;
        if (_api == null || rows.Count == 0) return;
        await Run(async () =>
        {
            await Task.WhenAll(rows.Select(r => _api.RefreshFeed(r.Feed.Id)));
            await LoadManage();
        }, $"{rows.Count}개를 새로 가져왔습니다.");
    }

    async void OnManageSetGroup(object? sender, RoutedEventArgs e)
    {
        var rows = ManageSelection;
        ManageGroupButton.Flyout?.Hide();
        if (_api == null || rows.Count == 0) return;
        var group = ManageGroupBox.Text ?? "";
        await Run(async () =>
        {
            foreach (var r in rows) await _api.SetCategory(r.Feed.Id, group);
            await LoadManage();
        }, $"{rows.Count}개의 그룹을 바꿨습니다.");
    }

    async void OnManageDelete(object? sender, RoutedEventArgs e)
    {
        var rows = ManageSelection;
        ManageDeleteButton.Flyout?.Hide();
        if (_api == null || rows.Count == 0) return;
        await Run(async () =>
        {
            foreach (var r in rows) await _api.DeleteFeed(r.Feed.Id);
            await LoadManage();
        }, $"{rows.Count}개를 삭제했습니다.");
    }

    async void OnAddFeed(object? sender, RoutedEventArgs e)
    {
        var url = (NewFeedBox.Text ?? "").Trim();
        if (_api == null || url == "") return;
        await Run(async () =>
        {
            var fd = await _api.AddFeed(url);
            NewFeedBox.Text = "";
            SubscribeButton.Flyout?.Hide();
            await LoadFeeds();
            await LoadEntries(reset: true);
            if (fd.Error != "") throw new ApiException("구독했지만 가져오지 못했습니다: " + fd.Error);
        }, "구독했습니다.");
    }
}
