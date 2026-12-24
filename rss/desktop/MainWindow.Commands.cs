using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace RssDesktop;

/// One list for the single-key shortcuts (OnShortcut), the `?` help line and the command palette, so they can't drift.
sealed record Command(string Key, string Name, Action Run, bool InPalette = true)
{
    public override string ToString() => $"{Name}    {Key}"; // palette row
}

partial class MainWindow
{
    Command[]? _commands;

    Command[] Commands => _commands ??=
    [
        new("s", "즐겨찾기 전환", () => OnStarSelected(null, new RoutedEventArgs())),
        new("m", "읽음 전환", async () =>
        {
            var items = SelectedEntries;
            if (items.Count > 0) await Run(() => SetRead(items, !items.All(i => i.Read)));
        }),
        new("M", "모두 읽음 (선택한 피드·그룹 전부)", () => OnReadAll(null, new RoutedEventArgs())),
        new("gx", "링크 열기", () => OnOpenSelected(null, new RoutedEventArgs())),
        new("j", "본문 아래로 스크롤", () => ScrollBody(1)),
        new("k", "본문 위로 스크롤", () => ScrollBody(-1)),
        new("J", "다음 글", () => MoveSelection(1)),
        new("K", "이전 글", () => MoveSelection(-1)),
        new("]p", "더 보기", () => { if (MoreButton.IsVisible) OnMore(null, new RoutedEventArgs()); }),
        new("r", "새로고침", () => OnRefresh(null, new RoutedEventArgs())),
        new("S", "요약", async () => await RunAi(Summarizer.Summary)),
        new("T", "본문 번역", async () => await RunAi(Summarizer.Translation)),
        new("H", "핵심 문장 형광펜 켜기·끄기", async () => await ToggleHighlight()),
        // Needs the pointer over the text or a selection, both gone once the palette has focus.
        new("t", "선택 범위·커서 밑 단어 번역", TranslateHere, InPalette: false),
        // Need the selection too; the palette (`A`'s list) is opened by A itself.
        new("a", "선택 부분 질문 (첫 스니펫)", AskDefault, InPalette: false),
        new("A", "선택 부분 질문 (스니펫 고르기·직접 입력)", AskPick, InPalette: false),
        new("gc", "질문을 채팅으로 이어가기", async () => await ContinueInChat()),
        new("yy", "링크 복사", () => OnCopyLinks(null, new RoutedEventArgs())),
        new("ym", "마크다운 링크 복사", () => OnCopyMarkdownLink(null, new RoutedEventArgs())),
        new("yb", "본문 복사", async () => await CopyText(_current == null ? null : _readerText, "본문")),
        new("ys", "요약문 복사", async () => await CopyText(_current == null ? null : Summarizer.Cached(_current.Dto.Id, Summarizer.Summary), "요약문")),
        new("yh", "본문 복사 (형광펜 부분 굵게)", async () => await CopyText(HighlightedMarkdown(), "형광펜 본문")),
        new("yt", "번역문 복사", async () => await CopyText(_current == null ? null : Summarizer.Cached(_current.Dto.Id, Summarizer.Translation), "번역문")),
        // The label closes when the palette opens, so keyboard only.
        new("yl", "번역 라벨 복사", async () => await CopyText(_tipResult, "번역 라벨"), InPalette: false),
        new("f", "문장 골라 선택", StartHop),
        new(":", "명령 팔레트", OpenPalette, InPalette: false),
        new("?", "단축키 도움말", () => Status.Text = ShortcutHelp),
    ];

    string ShortcutHelp => string.Join(" · ", Commands.Select(c => c.Key + " " + c.Name)) + " · Esc 요약 칸 닫기";

    // Palette key besides `:` — the editor convention, Cmd+Shift+P on macOS and Ctrl+Shift+P elsewhere.
    static readonly KeyGesture PaletteGesture = new(Key.P, KeyModifiers.Shift | (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control));

    /// Runs the command for a key (or the start of a two-key one: g, ], y). False → not a shortcut.
    bool RunShortcut(string? symbol)
    {
        var key = _keyPrefix + symbol;
        _keyPrefix = null;
        if (string.IsNullOrEmpty(symbol)) return false;
        if (Commands.FirstOrDefault(c => c.Key == key) is { } cmd) cmd.Run();
        else if (Commands.Any(c => c.Key.Length > key.Length && c.Key.StartsWith(key, StringComparison.Ordinal))) _keyPrefix = key;
        else return false;
        return true;
    }

    // Command palette: an overlay at the top of the window. Type to filter (name or key), ↑/↓, Enter runs, Esc or a click
    // elsewhere closes.
    Border? _palette;
    TextBox _paletteBox = null!;
    ListBox _paletteList = null!;
    IInputElement? _paletteReturn;
    Func<string, List<Command>>? _paletteSource; // query → rows; null = the command list

    void OpenPalette() => OpenPalette("명령 검색 — Enter 실행 · Esc 닫기", null);

    void OpenPalette(string placeholder, Func<string, List<Command>>? source)
    {
        _palette ??= BuildPalette();
        _paletteSource = source;
        _paletteBox.PlaceholderText = placeholder;
        _paletteReturn = FocusManager?.GetFocusedElement();
        _paletteBox.Text = "";
        FilterPalette();
        _palette.IsVisible = true;
        _paletteBox.Focus();
    }

    Border BuildPalette()
    {
        _paletteBox = new TextBox();
        _paletteList = new ListBox { MaxHeight = 380 };
        var palette = new Border
        {
            Width = 520, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 72, 0, 0), Padding = new Thickness(8), CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1), IsVisible = false,
            Child = new StackPanel { Spacing = 6, Children = { _paletteBox, _paletteList } },
        };
        palette.Bind(Border.BackgroundProperty, this.GetResourceObservable("PlainBg"));
        palette.Bind(Border.BorderBrushProperty, this.GetResourceObservable("Line"));
        _paletteBox.TextChanged += (_, _) => FilterPalette();
        // Tunnel: the TextBox would take ↑/↓/Enter before a plain handler sees them.
        _paletteBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Down or Key.Up when _paletteList.ItemCount > 0:
                    _paletteList.SelectedIndex = (_paletteList.SelectedIndex + (e.Key == Key.Down ? 1 : -1) + _paletteList.ItemCount) % _paletteList.ItemCount;
                    _paletteList.ScrollIntoView(_paletteList.SelectedIndex);
                    break;
                case Key.Enter: RunPaletteSelection(); break;
                case Key.Escape: ClosePalette(restoreFocus: true); break;
                default: return;
            }
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        _paletteList.Tapped += (_, _) => RunPaletteSelection();
        // Focus left the palette (a click elsewhere): close without pulling focus back.
        palette.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsKeyboardFocusWithinProperty && !palette.IsKeyboardFocusWithin) ClosePalette(restoreFocus: false);
        };
        ((Panel)Content!).Children.Add(palette);
        return palette;
    }

    void FilterPalette()
    {
        var q = _paletteBox.Text?.Trim() ?? "";
        _paletteList.ItemsSource = _paletteSource?.Invoke(q) ?? Commands
            .Where(c => c.InPalette && (q == "" || c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || c.Key == q))
            .ToList();
        _paletteList.SelectedIndex = 0;
    }

    void RunPaletteSelection()
    {
        if (_paletteList.SelectedItem is not Command cmd) return;
        ClosePalette(restoreFocus: true);
        cmd.Run();
    }

    void ClosePalette(bool restoreFocus)
    {
        if (_palette is not { IsVisible: true }) return;
        _palette.IsVisible = false;
        if (restoreFocus) (_paletteReturn as InputElement ?? EntryList).Focus();
    }
}
