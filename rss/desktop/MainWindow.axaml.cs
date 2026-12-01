using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace RssDesktop;

public partial class MainWindow : Window
{
    sealed record Settings(string ServerUrl, string Token);

    // ponytail: token stored in plain JSON under AppData, same trust level as the web app's localStorage.
    static readonly string SettingsPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "rss-desktop", "settings.json");

    ApiClient? _api;
    readonly ObservableCollection<EntryItem> _entries = [];
    Dictionary<long, string> _feedTitles = [];
    string? _next;
    EntryItem? _current;
    bool _suppressFeedSelection;

    public MainWindow()
    {
        InitializeComponent();
        EntryList.ItemsSource = _entries;
        var s = LoadSettings();
        UrlBox.Text = s.ServerUrl;
        TokenBox.Text = s.Token;
        if (s.ServerUrl != "" && s.Token != "") Opened += (_, _) => OnConnect(null, new RoutedEventArgs());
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
        var s = new Settings((UrlBox.Text ?? "").Trim(), (TokenBox.Text ?? "").Trim());
        _api = new ApiClient(s.ServerUrl, s.Token);
        await LoadFeeds();
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s));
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
    }

    async void OnFeedSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (!_suppressFeedSelection) await Run(() => LoadEntries(reset: true));
    }

    async void OnFilterChanged(object? sender, RoutedEventArgs e) => await Run(() => LoadEntries(reset: true));

    async void OnMore(object? sender, RoutedEventArgs e) => await Run(() => LoadEntries(reset: false));

    async void OnEntrySelected(object? sender, SelectionChangedEventArgs e)
    {
        if (_api == null || EntryList.SelectedItem is not EntryItem item) return;
        await Run(async () =>
        {
            var full = await _api.Entry(item.Dto.Id);
            _current = item;
            EntryTitle.Text = item.Title;
            EntryMeta.Text = string.Join(" · ", new[] { item.Meta, full.Author }.Where(s => s != ""));
            EntryBody.Text = Html.ToText(full.Content ?? "");
            OpenButton.IsEnabled = full.Url != "";
            StarButton.IsEnabled = UnreadButton.IsEnabled = true;
            UpdateStarButton();
            if (!item.Read)
            {
                await _api.Patch(item.Dto.Id, read: true);
                item.Read = true;
                await LoadFeeds();
            }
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
        await Run(async () =>
        {
            await _api.Patch(item.Dto.Id, read: false);
            item.Read = false;
            await LoadFeeds();
        });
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
            await LoadFeeds();
            await LoadEntries(reset: true);
            if (fd.Error != "") throw new ApiException("구독했지만 가져오지 못했습니다: " + fd.Error);
        }, "구독했습니다.");
    }
}
