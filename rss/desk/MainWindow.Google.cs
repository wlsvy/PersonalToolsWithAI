using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using GcalDesktop;

namespace RssDesktop;

/// Top categories: 0 RSS (reading area, weather backdrop), 1 일정·할 일, 2 메일 (gcal/desktop GooglePage on OS acrylic +
/// the soft wash tuned by Backdrop.cs). Header tabs or Ctrl+Tab / Ctrl+Shift+Tab.
partial class MainWindow
{
    int _tab;
    readonly DispatcherTimer _toastTimer = new();
    bool _backdropReady;
    ToggleButton[] Tabs => [TabRss, TabCalendar, TabMail];
    GooglePage? Google => GoogleHost.Child as GooglePage;

    static readonly ShortcutRow[] TabShortcuts =
    [
        new("", "Desk", true),
        new("Ctrl+Tab", "다음 탭 (RSS → 일정·할 일 → 메일)"),
        new("Ctrl+Shift+Tab", "이전 탭"),
        new("F5", "새로고침 (지금 탭, r 도 같음)"),
        new(OperatingSystem.IsMacOS() ? "Cmd+," : "Ctrl+,", "설정 열기·닫기"),
    ];

    // Settings key (D18): the platform convention, Cmd+, on macOS and Ctrl+, elsewhere.
    static readonly KeyGesture SettingsGesture = new(Key.OemComma, OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);

    // Same keys as rss/desktop's Commands (MainWindow.Commands.cs).
    static readonly ShortcutRow[] RssShortcuts =
    [
        .. TabShortcuts,
        new("", "목록", true),
        new("j / k", "본문 스크롤 아래 / 위"),
        new("J / K", "다음 / 이전 글"),
        new("m", "읽음 전환 (선택 전부)"),
        new("M", "모두 읽음 (Ctrl·Shift 클릭으로 고른 피드·그룹 전부)"),
        new("s", "즐겨찾기"),
        new("gx", "링크 열기"),
        new("]p", "더 보기"),
        new("r", "새로고침"),
        new("? / F1", "이 안내 열기·닫기 (Esc 닫기)"),
        new("", "복사", true),
        new("yy", "링크"),
        new("ym", "마크다운 링크"),
        new("yb", "본문"),
        new("ys / yt", "요약문 / 번역문"),
        new("yl", "번역 라벨 (t로 띄운 것)"),
        new("f", "문장 골라 선택"),
        new("", "Claude", true),
        new("S / T", "요약 / 본문 번역 (Esc 닫기)"),
        new("a / A", "선택 부분 질문 / 스니펫 고르기·직접 입력"),
        new("gc", "질문을 Claude 채팅으로 이어가기"),
        new("", "번역 라벨", true),
        new("t", "선택 범위, 없으면 커서 밑 단어"),
        new("", "명령", true),
        new(OperatingSystem.IsMacOS() ? ": / ⌘⇧P" : ": / Ctrl+Shift+P", "명령 팔레트"),
    ];

    void OnTab(object? sender, RoutedEventArgs e) => ShowTab(int.Parse((string)((Control)sender!).Tag!));

    void ShowTab(int tab)
    {
        var wasRss = _tab == 0;
        _tab = tab;
        if (tab > 0)
        {
            // Created on first open: the page signs in as soon as it is attached.
            if (Google == null)
            {
                var page = new GooglePage
                {
                    OpenLink = url => _ = OpenLink(new Uri(url)),
                    HeaderVisible = false,
                    HostShortcuts = TabShortcuts,
                    NotifyHost = ShowToast,
                };
                page.CategoryChanged += mail => { _tab = mail ? 2 : 1; SyncTabs(); }; // page's own 1/2 keys
                GoogleHost.Child = page;
            }
            Google!.ShowCategory(mail: tab == 2);
            if (wasRss) UseAcrylic();
        }
        else if (!wasRss)
        {
            AcrylicLayers.IsVisible = BackdropCard.IsVisible = false;
            _ = ApplyBackground(); // rss's own: weather scene or acrylic, per settings
        }
        RssGuide.IsVisible = false;
        GoogleHost.IsVisible = tab > 0;
        ReadingArea.IsVisible = tab == 0;
        SyncTabs();
    }

    // ponytail: rss's 30-minute weather refresh can re-show its scene under these layers while a Google tab is open;
    // the wash is mostly opaque so it stays acceptable. Guard ApplyBackground if it shows through.
    void UseAcrylic()
    {
        if (!_backdropReady)
        {
            InitBackdrop();
            _backdropReady = true;
        }
        Backdrop.IsVisible = false;
        TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur];
        PlainLayer.IsVisible = ActualTransparencyLevel == WindowTransparencyLevel.None;
        AcrylicLayers.IsVisible = true;
    }

    /// rss writes every message to the hidden Status line; each change becomes a toast ("…" = busy, "" = clear).
    void OnDeskOpened(object? sender, EventArgs e)
    {
        MacAppIcon.Apply();
        SettingsMenuItem.InputGesture = SettingsGesture; // shown next to the menu entry (⌘, on macOS)
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Toast.Opacity = 0; };
        Status.PropertyChanged += (_, a) => { if (a.Property == TextBlock.TextProperty) StatusToast(); };
        StatusToast(); // set in the constructor, before this handler existed
    }

    void StatusToast()
    {
        var text = Status.Text ?? "";
        if (text is "" or "…") return;
        ShowToast(text, text.StartsWith("오류"), 0);
    }

    /// Bottom-right toast; errors stay longer and in the Danger color. A new message replaces the current one.
    void ShowToast(string text, bool error, double seconds)
    {
        ToastText.Text = text;
        Toast.Classes.Set("error", error);
        Toast.Opacity = 1;
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(seconds > 0 ? seconds : error ? 8 : Math.Clamp(text.Length / 15.0, 2.5, 6));
        _toastTimer.Start();
    }

    void SyncTabs()
    {
        for (var i = 0; i < Tabs.Length; i++) Tabs[i].IsChecked = i == _tab;
    }

    /// Icon menu → 설정. Posted so the closing menu does not light-dismiss the flyout it opens.
    void OnMenuSettings(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() => SettingsButton.Flyout?.ShowAt(AppMenuButton));

    /// Icon menu → 단축키: the guide of the tab in view.
    void OnGuideButton(object? sender, RoutedEventArgs e)
    {
        if (_tab == 0) ToggleRssGuide();
        else Google?.ToggleGuideFromHost();
    }

    /// Enter in the feed box subscribes (the flyout's default button is 연결, for the server fields).
    void OnNewFeedKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        OnAddFeed(sender, e);
        e.Handled = true;
    }

    void OnSettingsManage(object? sender, RoutedEventArgs e)
    {
        SettingsButton.Flyout?.Hide();
        if (_tab != 0) ShowTab(0); // feed management replaces the RSS reading view
        OnOpenManage(sender, e);
    }

    /// Opens the acrylic backdrop card; it only shows on the Google tabs, so go to one first.
    void OnSettingsBackdrop(object? sender, RoutedEventArgs e)
    {
        SettingsButton.Flyout?.Hide();
        if (_tab == 0) ShowTab(1);
        BackdropCard.IsVisible = true;
    }

    void ToggleRssGuide()
    {
        RssGuide.Rows = RssShortcuts;
        RssGuide.IsVisible = !RssGuide.IsVisible;
    }

    /// Runs before rss's own shortcut rules. Ctrl+Tab cycles the categories (also while typing). On the RSS tab it adds
    /// the guide (? / F1 / Esc); on a Google tab every other key goes to the page (rss's j/k would act on the hidden list).
    bool GoogleShortcut(KeyEventArgs e)
    {
        if (e.Key == Key.Tab && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            ShowTab((_tab + (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 2 : 1)) % 3);
            return true;
        }
        if (SettingsGesture.Matches(e))
        {
            if (SettingsButton.Flyout is { IsOpen: true } flyout) flyout.Hide();
            else OnMenuSettings(null, e);
            return true;
        }
        if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.None)
        {
            if (_tab == 0) OnRefresh(null, e);
            else Google?.HandleKey("r");
            return true;
        }
        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift) || FocusManager?.GetFocusedElement() is TextBox) return false;
        if (e.Key == Key.Escape && BackdropCard.IsVisible)
        {
            OnBackdropClose(null, e);
            return true;
        }
        if (_tab == 0)
        {
            if (e.Key == Key.F1 || e.KeySymbol == "?" && _keyPrefix == null) ToggleRssGuide();
            else if (e.Key == Key.Escape && RssGuide.IsVisible) RssGuide.IsVisible = false;
            else return false;
            return true;
        }
        var key = e.Key switch { Key.F1 => "F1", Key.Escape => "Esc", _ => e.KeySymbol };
        if (key != null) Google?.HandleKey(key);
        return true;
    }
}
