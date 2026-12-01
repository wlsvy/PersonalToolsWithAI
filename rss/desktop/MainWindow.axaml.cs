using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RssDesktop;

public partial class MainWindow : Window
{
    /// Scene = "auto" (follow weather), "off" (OS acrylic/mica) or a Scene name (fixed, for preview).
    sealed record Settings(string ServerUrl, string Token, string City = "Seoul", string Scene = "auto");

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
    Settings _settings;
    bool _backgroundReady;
    readonly DispatcherTimer _weatherTimer = new() { Interval = TimeSpan.FromMinutes(30) };

    public MainWindow()
    {
        InitializeComponent();
        EntryList.ItemsSource = _entries;
        var s = _settings = LoadSettings();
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
        _backgroundReady = true;
        _weatherTimer.Tick += async (_, _) => await ApplyBackground();
        _weatherTimer.Start();
        _ = ApplyBackground();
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
        // Acrylic-style chip: accent tint fading into the soft accent, like frosted glass.
        WeatherChip.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(WithAlpha(look.Accent, 0x48), 0), new GradientStop(WithAlpha(look.AccentSoft, 0xB0), 1) },
        };
        WeatherChip.BorderBrush = new SolidColorBrush(WithAlpha(look.Accent, 0x66));
        WeatherLabel.Foreground = new SolidColorBrush(look.AccentInk);
        WeatherChip.IsVisible = true;
    }

    static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    async void OnSceneChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_backgroundReady || SceneBox.SelectedIndex < 0) return;
        _settings = _settings with { Scene = SceneModes[SceneBox.SelectedIndex] };
        SaveSettings();
        await ApplyBackground();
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

    long? SelectedFeedId => (FeedList.SelectedItem as FeedItem)?.Id;

    /// Runs an action and shows its error in the status bar instead of crashing.
    async Task Run(Func<Task> action, string? done = null)
    {
        try
        {
            Status.Text = "…";
            await action();
            Status.Text = done ?? "";
        }
        catch (Exception e)
        {
            Status.Text = "오류: " + e.Message;
        }
    }

    async void OnConnect(object? sender, RoutedEventArgs e) => await Run(async () =>
    {
        var s = _settings = _settings with { ServerUrl = (UrlBox.Text ?? "").Trim(), Token = (TokenBox.Text ?? "").Trim() };
        _api = new ApiClient(s.ServerUrl, s.Token);
        await LoadFeeds();
        SaveSettings();
        SettingsButton.Flyout?.Hide();
        ServerLabel.Text = Uri.TryCreate(s.ServerUrl, UriKind.Absolute, out var u) ? u.Authority : s.ServerUrl;
        await LoadEntries(reset: true);
    }, "연결했습니다.");

    async Task LoadFeeds()
    {
        if (_api == null) throw new InvalidOperationException("먼저 연결하세요.");
        var feeds = await _api.Feeds();
        _feedTitles = feeds.ToDictionary(f => f.Id, f => f.Title == "" ? f.Url : f.Title);
        var keep = SelectedFeedId;
        List<FeedItem> items = [new(null, "전체", feeds.Sum(f => f.Unread), ""), .. feeds.Select(f => new FeedItem(f.Id, _feedTitles[f.Id], f.Unread, f.Error))];
        _suppressFeedSelection = true;
        FeedList.ItemsSource = items;
        FeedList.SelectedItem = items.FirstOrDefault(i => i.Id == keep) ?? items[0];
        _suppressFeedSelection = false;
    }

    async Task LoadEntries(bool reset)
    {
        if (_api == null) return;
        var page = await _api.Entries(SelectedFeedId, UnreadOnly.IsChecked == true, reset ? null : _next);
        if (reset) _entries.Clear();
        foreach (var dto in page.Entries) _entries.Add(new EntryItem(dto, _feedTitles.GetValueOrDefault(dto.FeedId, "")));
        _next = page.Next;
        MoreButton.IsVisible = _next != null;
        ListEmpty.IsVisible = _entries.Count == 0;
        ListTitle.Text = (FeedList.SelectedItem as FeedItem)?.Title ?? "전체";
    }

    async void OnFeedSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (!_suppressFeedSelection) await Run(() => LoadEntries(reset: true));
    }

    async void OnFilterChanged(object? sender, RoutedEventArgs e) => await Run(() => LoadEntries(reset: true));

    async void OnMore(object? sender, RoutedEventArgs e) => await Run(() => LoadEntries(reset: false));

    async void OnEntrySelected(object? sender, SelectionChangedEventArgs e)
    {
        // Show the item just clicked; Ctrl/Shift-clicks that only remove items keep the reader as is.
        if (_api == null || e.AddedItems.Count == 0 || e.AddedItems[e.AddedItems.Count - 1] is not EntryItem item) return;
        await Run(async () =>
        {
            var full = await _api.Entry(item.Dto.Id);
            _current = item;
            EntryFeed.Text = item.FeedTitle.ToUpperInvariant();
            EntryTitle.Text = item.Title;
            EntryMeta.Text = string.Join(" · ", new[] { full.Author, item.Meta.Split(" · ")[^1] }.Where(s => s != ""));
            var body = Html.ToText(full.Content ?? "");
            EntryBody.Text = body == "" ? "(본문 없음 — 원문 열기로 확인하세요)" : body;
            OpenButton.IsEnabled = full.Url != "";
            UpdateStarButton();
            ReaderEmpty.IsVisible = false;
            Reader.IsVisible = true;
            Reader.Offset = default;
            // Picking several (to open them together) shouldn't mark each one read on the way.
            if (SelectedEntries.Count == 1) await SetRead([item], true);
        });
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
        OpenSelectedItem.Header = "↗ 원문 열기" + n;
        StarSelectedItem.Header = (items.All(i => i.Starred) ? "★ 즐겨찾기 해제" : "☆ 즐겨찾기") + n;
    }

    async void OnOpenSelected(object? sender, RoutedEventArgs e)
    {
        var items = SelectedEntries.Where(i => Uri.TryCreate(i.Dto.Url, UriKind.Absolute, out _)).ToList();
        await Run(async () =>
        {
            foreach (var i in items) await Launcher.LaunchUriAsync(new Uri(i.Dto.Url));
            await SetRead(items, true);
        }, $"{items.Count}개를 열었습니다.");
    }

    async void OnCopyLinks(object? sender, RoutedEventArgs e)
    {
        var urls = SelectedEntries.Select(i => i.Dto.Url).Where(u => u != "").ToList();
        if (Clipboard is { } cb) await Run(() => cb.SetTextAsync(string.Join(Environment.NewLine, urls)), $"링크 {urls.Count}개를 복사했습니다.");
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

    void UpdateStarButton() => StarButton.Content = _current?.Starred == true ? "★ 즐겨찾기 해제" : "☆ 즐겨찾기";

    async void OnOpen(object? sender, RoutedEventArgs e)
    {
        if (_current is { Dto.Url: var url } && Uri.TryCreate(url, UriKind.Absolute, out var uri))
            await Run(() => Launcher.LaunchUriAsync(uri));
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
        if (_api == null) return;
        await Run(async () =>
        {
            await _api.ReadAll(SelectedFeedId);
            await LoadFeeds();
            await LoadEntries(reset: true);
        });
    }

    async void OnRefresh(object? sender, RoutedEventArgs e)
    {
        if (_api == null) return;
        await Run(async () =>
        {
            if (SelectedFeedId is { } id)
            {
                var fd = await _api.RefreshFeed(id);
                if (fd.Error != "") throw new ApiException(fd.Error);
            }
            await LoadFeeds();
            await LoadEntries(reset: true);
        });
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
