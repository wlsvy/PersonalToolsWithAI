using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace EditorDesktop;

/// Command palette and app-wide shortcuts. The palette also serves as the text prompt (new file name) and the
/// choice prompt (unsaved changes, delete): Ctrl+Shift+P (Cmd+Shift+P on macOS) opens commands, typing filters,
/// ↑/↓ pick, Enter runs, Esc closes.
public partial class ProbeWindow
{
    /// Title is a function so a toggle can say what it will do now.
    sealed record PaletteCommand(Func<string> Title, Action Run);

    List<PaletteCommand> _commands = [];
    List<PaletteCommand> _items = [];
    List<PaletteCommand> _shown = [];
    Action<string>? _submit; // set while the palette is a text prompt
    GridLength _logWidth;

    void InitPalette()
    {
        _commands =
        [
            new(() => "작업 디렉터리 설정", SetWorkingDirectory),
            new(() => "파일 열기", OpenFiles),
            new(() => "새 파일", NewFile),
            new(() => "파일 저장 (Ctrl+S)", () => SaveCurrent()),
            new(() => "버퍼 닫기", CloseCurrent),
            new(() => "파일 지우기", DeleteCurrentFile),
            new(() => "다음 버퍼 (Ctrl+Tab)", () => CycleBuffer(1)),
            new(() => "이전 버퍼 (Ctrl+Shift+Tab)", () => CycleBuffer(-1)),
            new(() => "단축키 안내 (F1)", OpenHelp),
            new(() => LogPanel.IsVisible ? "디버그 로그 창 닫기" : "디버그 로그 창 열기", ToggleLog),
        ];
        // Tunnel on the window so these work whatever has focus, before AvaloniaEdit or the vim layer see them.
        AddHandler(KeyDownEvent, OnGlobalKey, RoutingStrategies.Tunnel);
        Palette.AddHandler(KeyDownEvent, OnPaletteKey, RoutingStrategies.Tunnel);
        PaletteInput.TextChanged += (_, _) => FilterPalette();
        // Clicking back into the editor dismisses overlays (list items may take focus, so not on LostFocus).
        Editor.TextArea.GotFocus += (_, _) =>
        {
            ClosePalette(focusEditor: false);
            Help.IsVisible = false;
        };
        PaletteList.Tapped += (_, _) => RunSelected();
    }

    void OnGlobalKey(object? sender, KeyEventArgs e)
    {
        var command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        var m = e.KeyModifiers;
        bool Is(Key key, PhysicalKey physical) => e.Key == key || e.PhysicalKey == physical;
        if (m == (command | KeyModifiers.Shift) && Is(Key.P, PhysicalKey.P))
        {
            if (Palette.IsVisible) ClosePalette();
            else ShowList(null, _commands);
        }
        else if (m == KeyModifiers.None && e.Key == Key.F1) ToggleHelp();
        else if (m == command && Is(Key.S, PhysicalKey.S)) SaveCurrent();
        // rss/desk: Ctrl+Tab moves between tabs on both OS; here the tabs are buffers.
        else if (e.Key == Key.Tab && m == KeyModifiers.Control) CycleBuffer(1);
        else if (e.Key == Key.Tab && m == (KeyModifiers.Control | KeyModifiers.Shift)) CycleBuffer(-1);
        else return;
        e.Handled = true;
    }

    void ShowList(string? title, List<PaletteCommand> items)
    {
        _submit = null;
        _items = items;
        OpenPalette(title, title == null ? "명령 검색" : "고르세요 (↑/↓, Enter)", "");
        PaletteList.IsVisible = true;
        FilterPalette();
    }

    /// The choice prompt; the first item is selected, so put the safe one first for destructive actions.
    void ShowChoices(string title, List<PaletteCommand> choices) => ShowList(title, choices);

    void ShowInput(string title, string initial, Action<string> submit)
    {
        _items = [];
        OpenPalette(title, "Enter로 확인, Esc로 취소", initial);
        _submit = submit;
        PaletteList.IsVisible = false;
        PaletteInput.CaretIndex = initial.Length;
    }

    void OpenPalette(string? title, string placeholder, string text)
    {
        Help.IsVisible = false;
        PaletteTitle.Text = title;
        PaletteTitle.IsVisible = title != null;
        PaletteInput.PlaceholderText = placeholder;
        PaletteInput.Text = text;
        Palette.IsVisible = true;
        PaletteInput.Focus();
    }

    void ClosePalette(bool focusEditor = true)
    {
        if (!Palette.IsVisible) return;
        Palette.IsVisible = false;
        _submit = null;
        if (focusEditor) Editor.Focus();
    }

    void FilterPalette()
    {
        if (_submit != null) return;
        var query = PaletteInput.Text?.Trim() ?? "";
        _shown = _items.Where(c => c.Title().Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        PaletteList.ItemsSource = _shown.Select(c => c.Title()).ToList();
        PaletteList.SelectedIndex = _shown.Count > 0 ? 0 : -1;
    }

    void OnPaletteKey(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: ClosePalette(); break;
            case Key.Enter: RunSelected(); break;
            case Key.Down when _shown.Count > 0: PaletteList.SelectedIndex = (PaletteList.SelectedIndex + 1) % _shown.Count; break;
            case Key.Up when _shown.Count > 0: PaletteList.SelectedIndex = (PaletteList.SelectedIndex - 1 + _shown.Count) % _shown.Count; break;
            default: return;
        }
        e.Handled = true;
    }

    void RunSelected()
    {
        if (_submit is { } submit)
        {
            var text = PaletteInput.Text ?? "";
            ClosePalette();
            submit(text);
            return;
        }
        if (PaletteList.SelectedIndex is var i && (i < 0 || i >= _shown.Count)) return;
        var command = _shown[i];
        var title = command.Title();
        ClosePalette();
        command.Run();
        Add($"── palette: {title}");
    }

    void ToggleLog()
    {
        var show = !LogPanel.IsVisible;
        var columns = Layout.ColumnDefinitions;
        if (!show) _logWidth = columns[4].Width; // keep what the splitter left
        LogPanel.IsVisible = LogSplitter.IsVisible = show;
        columns[3].Width = new GridLength(show ? 4 : 0);
        columns[4].Width = show ? _logWidth : new GridLength(0);
    }
}
