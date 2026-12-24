using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace GcalDesktop;


public partial class GooglePage : UserControl
{
    // Shortcut guide content (? / F1). Keep README's key list in sync.
    static readonly ShortcutRow[] Shortcuts =
    [
        new("", "공통", true),
        new("1 / 2", "일정·할 일 / 메일"),
        new("j / k", "아래 / 위"),
        new("J / K", "선택 범위 넓히기 (Shift·Ctrl+클릭도 됨)"),
        new("r", "새로고침"),
        new("? / F1", "이 안내 열기·닫기 (Esc 닫기)"),
        new("", "메일", true),
        new("m", "읽음 전환 (선택 전부)"),
        new("d", "휴지통으로 (선택 전부)"),
        new("yb", "본문 복사"),
        new("gx", "Gmail에서 열기 (더블클릭도 됨)"),
        new("", "일정 · 할 일", true),
        new("h / l", "일정 / 할 일 목록으로 (고른 것은 두 목록 모두 유지)"),
        new("gx", "제목의 링크 열기 (두 목록에서 고른 것 전부)"),
        new("Esc", "두 목록의 선택 해제"),
        new("", "할 일", true),
        new("x", "완료 (선택 전부)"),
        new("a", "할 일 입력칸으로 (Enter 추가, Esc 나가기)"),
    ];
    readonly DispatcherTimer _toastTimer = new();
    const int MailCount = 100;

    GoogleApi? _api;
    readonly ObservableCollection<MailRow> _mails = [];
    readonly Dictionary<string, string> _bodies = []; // mail id → body text, for this session
    MailRow? _shown; // mail in the reader
    string? _keyPrefix;
    // Keyboard range selection in the active list: _anchor..._cursor. _keyMoving = selection change came from j/k/J/K.
    int _anchor = -1, _cursor = -1;
    bool _keyMoving;
    bool _eventsActive; // calendar view: j/k/J/K act on EventList (h) or TaskList (l); both keep their selection

    public GooglePage()
    {
        InitializeComponent();
        MailList.ItemsSource = _mails;
        Guide.Rows = Shortcuts;
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); Toast.Opacity = 0; };
        AttachedToVisualTree += (_, _) => { if (_api == null) OnRefresh(null, new RoutedEventArgs()); };
        foreach (var list in new[] { EventList, TaskList })
            list.AddHandler(TappedEvent, OnTextTapped, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// Selectable titles take the pointer press, so a plain click on the text (no drag-selection) toggles the row like a click beside it.
    static void OnTextTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is not Visual v || v.FindAncestorOfType<SelectableTextBlock>(includeSelf: true) is not { } text
            || text.SelectionStart != text.SelectionEnd || v.FindAncestorOfType<ListBoxItem>() is not { } item) return;
        item.IsSelected = !item.IsSelected;
    }

    bool MailMode => MailView.IsVisible;
    ListBox Active => MailMode ? MailList : _eventsActive ? EventList : TaskList;

    /// Keys forwarded by the host window (it skips TextBox focus and Ctrl/Alt, like rss/desktop's OnShortcut). true = handled.
    /// Accepts single keys ("g" then "x") or the joined two-key form ("gx") that rss/desktop's OnShortcut builds,
    /// plus "F1" and "Esc" (named keys have no KeySymbol, so the host passes these names).
    public bool HandleKey(string key)
    {
        key = _keyPrefix + key;
        _keyPrefix = null;
        switch (key)
        {
            case "g" or "y": _keyPrefix = key; break;
            case "1": ShowCategory(mail: false); break;
            case "2": ShowCategory(mail: true); break;
            case "j": Move(1, extend: false); break;
            case "k": Move(-1, extend: false); break;
            case "J": Move(1, extend: true); break;
            case "K": Move(-1, extend: true); break;
            case "m" when MailMode: _ = ToggleRead(); break;
            case "d" when MailMode: _ = Trash(); break;
            case "gx" when MailMode: OpenMail(); break;
            case "gx": OpenTitleLinks(); break;
            case "h" when !MailMode: UseList(events: true); break;
            case "l" when !MailMode: UseList(events: false); break;
            case "yb" when MailMode: _ = CopyBody(); break;
            case "x" when !MailMode: _ = Complete(TaskList.SelectedItems?.OfType<TaskRow>().ToList() ?? []); break;
            case "a" when !MailMode: NewTask.Focus(); break;
            case "r": OnRefresh(null, new RoutedEventArgs()); break;
            case "?" or "F1": ToggleGuide(); break;
            case "Esc" when Guide.IsVisible: ToggleGuide(); break;
            case "Esc" when !MailMode && (EventList.SelectedItems?.Count > 0 || TaskList.SelectedItems?.Count > 0):
                EventList.SelectedItems?.Clear();
                TaskList.SelectedItems?.Clear();
                _anchor = _cursor = -1;
                break;
            default: return false;
        }
        return true;
    }

    void OnCategory(object? sender, RoutedEventArgs e) => ShowCategory(mail: sender == CatMail);

    /// Raised with mail = true/false whenever the category changes (buttons, 1/2, or ShowCategory).
    public event Action<bool>? CategoryChanged;

    /// Host's own keys, listed above the page's in the guide (rss/desk: Ctrl+Tab).
    public IEnumerable<ShortcutRow> HostShortcuts { set => Guide.Rows = [.. value, .. Shortcuts]; }

    /// false when the host has its own category tabs, guide and backdrop buttons (rss/desk): hides the header row.
    public bool HeaderVisible { set => Header.IsVisible = value; }

    /// Shortcut guide open/close, for a host's own guide button.
    public void ToggleGuideFromHost() => ToggleGuide();

    public void ShowCategory(bool mail)
    {
        CategoryChanged?.Invoke(mail);
        CalendarView.IsVisible = !mail;
        MailView.IsVisible = mail;
        CatCalendar.IsChecked = !mail;
        CatMail.IsChecked = mail;
        _anchor = _cursor = Active.SelectedIndex;
    }

    /// h/l: which calendar-view list j/k/J/K drive. The other list keeps its selection, so gx can act on both.
    void UseList(bool events)
    {
        _eventsActive = events;
        _anchor = _cursor = Active.SelectedIndex;
    }

    /// j/k move a single selection; J/K grow or shrink the range from the anchor (like Shift+arrows).
    void Move(int step, bool extend)
    {
        var list = Active;
        if (list.ItemCount == 0) return;
        _cursor = Math.Clamp(_cursor + step, 0, list.ItemCount - 1);
        if (!extend || _anchor < 0) _anchor = _cursor;
        _keyMoving = true;
        list.Selection.BeginBatchUpdate();
        list.Selection.Clear();
        list.Selection.SelectRange(Math.Min(_anchor, _cursor), Math.Max(_anchor, _cursor));
        list.Selection.EndBatchUpdate();
        _keyMoving = false;
        list.ScrollIntoView(_cursor);
        if (list == MailList) _ = ShowMail(_mails[_cursor]);
    }

    /// Mouse selection: the clicked item becomes the keyboard cursor and, in mail, the one in the reader.
    void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_keyMoving || sender is not ListBox list) return;
        // A mouse pick in a calendar-view list makes it the keyboard list (not a refresh clearing it).
        if (list != MailList && e.AddedItems.Count > 0) _eventsActive = list == EventList;
        var clicked = e.AddedItems.Count > 0 ? list.Items.IndexOf(e.AddedItems[^1]) : list.SelectedIndex;
        if (list == Active) _anchor = _cursor = clicked;
        if (list == MailList && clicked >= 0) _ = ShowMail(_mails[clicked]);
    }

    async void OnRefresh(object? sender, RoutedEventArgs e) => await Run("불러왔어요", async () =>
    {
        if (_api == null)
        {
            Notify("로그인 중… (처음이면 브라우저에서 허용해 주세요)", seconds: 180);
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            var api = await GoogleApi.SignIn(cts.Token);
            api.Reauthenticating = () => Dispatcher.UIThread.Post(
                () => Notify("토큰이 만료되어 다시 로그인합니다… (브라우저에서 허용해 주세요)", seconds: 180));
            _api = api;
        }
        var events = _api.Events(7, CancellationToken.None);
        var tasks = _api.Tasks(CancellationToken.None);
        var mails = _api.Mails(MailCount, CancellationToken.None);
        EventList.ItemsSource = await events;
        NoEvents.IsVisible = (await events).Count == 0;
        TaskList.ItemsSource = await tasks;
        _mails.Clear();
        foreach (var m in await mails) _mails.Add(m); // last, so a Gmail failure still shows events and tasks
        _anchor = _cursor = -1;
    });

    async Task ReloadTasks() => TaskList.ItemsSource = await _api!.Tasks(CancellationToken.None);

    // ---- mail ----

    List<MailRow> SelectedMails => MailList.SelectedItems?.OfType<MailRow>().ToList() ?? [];

    async Task ShowMail(MailRow m)
    {
        if (_api == null || _shown == m) return;
        _shown = m;
        ReaderSubject.Text = m.Subject;
        ReaderMeta.Text = $"{m.FromFull} · {m.When}";
        if (_bodies.TryGetValue(m.Id, out var cached)) { ReaderBody.Text = cached; return; }
        ReaderBody.Text = "불러오는 중…";
        try
        {
            var body = _bodies[m.Id] = await _api.Body(m.Id, CancellationToken.None);
            if (_shown == m) ReaderBody.Text = body;
        }
        catch (Exception ex)
        {
            if (_shown == m) ReaderBody.Text = ex.Message;
        }
    }

    async void OnMailToggleRead(object? sender, RoutedEventArgs e) => await ToggleRead();
    async void OnMailTrash(object? sender, RoutedEventArgs e) => await Trash();
    void OnMailOpen(object? sender, RoutedEventArgs e) => OpenMail();
    async void OnCopyBody(object? sender, RoutedEventArgs e) => await CopyBody();

    /// Like rss `m`: any unread in the selection → mark all read, else mark all unread. Rows are replaced in place.
    Task ToggleRead()
    {
        var picked = SelectedMails;
        if (_api == null || picked.Count == 0) return Task.CompletedTask;
        var read = picked.Any(m => m.Unread);
        return Run($"{picked.Count}개를 {(read ? "읽음" : "안 읽음")}으로 표시했어요", async () =>
        {
            await _api.SetRead(picked.Select(m => m.Id), read, CancellationToken.None);
            _keyMoving = true;
            foreach (var m in picked)
            {
                var i = _mails.IndexOf(m);
                if (i < 0) continue;
                _mails[i] = m with { Unread = !read };
                MailList.Selection.Select(i);
            }
            _keyMoving = false;
        });
    }

    Task Trash()
    {
        var picked = SelectedMails;
        if (_api == null || picked.Count == 0) return Task.CompletedTask;
        return Run($"{picked.Count}개를 휴지통으로 옮겼어요", async () =>
        {
            await _api.Trash(picked.Select(m => m.Id), CancellationToken.None);
            var next = picked.Min(m => _mails.IndexOf(m));
            foreach (var m in picked) _mails.Remove(m);
            _anchor = _cursor = Math.Min(next, _mails.Count - 1);
            if (_cursor >= 0) { MailList.SelectedIndex = _cursor; await ShowMail(_mails[_cursor]); }
            else { _shown = null; ReaderSubject.Text = ReaderMeta.Text = ReaderBody.Text = ""; }
        });
    }

    /// Set by a host with its own browser choice (rss/desktop: chosen browser/profile); null = OS default browser.
    public Action<string>? OpenLink { get; set; }

    void Open(string url)
    {
        if (OpenLink != null) OpenLink(url);
        else Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    void OpenMail()
    {
        if (_shown is { } m) Open($"https://mail.google.com/mail/u/0/#inbox/{m.ThreadId}");
    }

    /// gx in the calendar view: the link in each selected event and task title (plain URL or markdown "[글](url)").
    void OpenTitleLinks()
    {
        var titles = (EventList.SelectedItems?.OfType<EventRow>().Select(e => e.Title) ?? [])
            .Concat(TaskList.SelectedItems?.OfType<TaskRow>().Select(t => t.Title) ?? []);
        var links = titles.Select(GoogleApi.LinkIn).OfType<string>().Distinct().ToList();
        if (links.Count == 0) Notify("링크가 없어요.");
        foreach (var url in links) Open(url);
    }

    async Task CopyBody()
    {
        var text = _shown != null && _bodies.TryGetValue(_shown.Id, out var b) ? b : null;
        if (string.IsNullOrEmpty(text) || TopLevel.GetTopLevel(this)?.Clipboard is not { } cb)
        {
            Notify("복사할 본문이 없어요.");
            return;
        }
        await cb.SetTextAsync(text);
        Notify("본문을 복사했어요.");
    }

    // ---- tasks ----

    async void OnNewTaskKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Focus(); e.Handled = true; return; }
        if (e.Key != Key.Enter || string.IsNullOrWhiteSpace(NewTask.Text) || _api == null) return;
        e.Handled = true;
        var title = NewTask.Text.Trim();
        NewTask.Text = "";
        await Run($"추가했어요: {title}", async () =>
        {
            await _api.AddTask(title, CancellationToken.None);
            await ReloadTasks();
        });
    }

    async void OnTaskChecked(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: TaskRow t }) await Complete([t]);
    }

    async void OnTasksComplete(object? sender, RoutedEventArgs e) => await Complete(TaskList.SelectedItems?.OfType<TaskRow>().ToList() ?? []);

    Task Complete(List<TaskRow> picked) => _api == null || picked.Count == 0 ? Task.CompletedTask : Run($"{picked.Count}개를 완료했어요", async () =>
    {
        foreach (var t in picked) await _api.Complete(t.Id, CancellationToken.None);
        await ReloadTasks();
        _anchor = _cursor = -1;
    });

    void OnGuide(object? sender, RoutedEventArgs e) => ToggleGuide();

    Action? _backdropAction;

    /// Set by a host that owns a tunable backdrop (the sample window); shows the 배경 button. rss/desktop leaves it null.
    public Action? BackdropAction
    {
        get => _backdropAction;
        set { _backdropAction = value; BackdropButton.IsVisible = value != null; }
    }

    void OnBackdrop(object? sender, RoutedEventArgs e)
    {
        Guide.IsVisible = false; // same corner
        _backdropAction?.Invoke();
    }

    void ToggleGuide()
    {
        Guide.IsVisible = !Guide.IsVisible;
        if (Guide.IsVisible) Toast.Opacity = 0; // same corner
    }

    /// Top-right toast; errors stay longer and in the Danger color. A new message replaces the current one.
    /// Set by a host with its own toast (rss/desk, bottom-right); null = the page's top-right toast.
    public Action<string, bool, double>? NotifyHost { get; set; }

    void Notify(string text, bool error = false, double seconds = 0)
    {
        if (NotifyHost != null)
        {
            NotifyHost(text, error, seconds);
            return;
        }
        ToastText.Text = text;
        Toast.Classes.Set("error", error);
        Toast.Opacity = 1;
        _toastTimer.Stop();
        _toastTimer.Interval = TimeSpan.FromSeconds(seconds > 0 ? seconds : error ? 8 : 2.5);
        _toastTimer.Start();
    }

    /// Spinner + toast around one call; errors become a toast instead of crashing.
    async Task Run(string done, Func<Task> work)
    {
        Spinner.IsVisible = MailSpinner.IsVisible = true;
        try
        {
            await work();
            Notify(done);
        }
        catch (Exception ex)
        {
            Notify(ex.Message, error: true);
        }
        finally
        {
            Spinner.IsVisible = MailSpinner.IsVisible = false;
        }
    }
}
