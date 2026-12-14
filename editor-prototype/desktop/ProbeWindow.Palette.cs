using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace EditorDesktop;

/// Command palette: Ctrl+Shift+P (Cmd+Shift+P on macOS) opens it, typing filters, ↑/↓ pick, Enter runs, Esc closes.
public partial class ProbeWindow
{
    /// Title is a function so a toggle can say what it will do now.
    sealed record PaletteCommand(Func<string> Title, Action Run);

    List<PaletteCommand> _commands = [];
    List<PaletteCommand> _shown = [];
    GridLength _logWidth;

    void InitPalette()
    {
        _commands =
        [
            new(() => LogPanel.IsVisible ? "디버그 로그 창 닫기" : "디버그 로그 창 열기", ToggleLog),
        ];
        // Tunnel on the window so the shortcut works whatever has focus, before AvaloniaEdit or the vim layer see it.
        AddHandler(KeyDownEvent, OnPaletteShortcut, RoutingStrategies.Tunnel);
        Palette.AddHandler(KeyDownEvent, OnPaletteKey, RoutingStrategies.Tunnel);
        PaletteInput.TextChanged += (_, _) => FilterPalette();
        // Clicking back into the editor dismisses the palette (list items may take focus, so not on LostFocus).
        Editor.TextArea.GotFocus += (_, _) => ClosePalette(focusEditor: false);
        PaletteList.Tapped += (_, _) => RunSelected();
    }

    void OnPaletteShortcut(object? sender, KeyEventArgs e)
    {
        var command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        if (e.KeyModifiers != (command | KeyModifiers.Shift) || (e.PhysicalKey != PhysicalKey.P && e.Key != Key.P)) return;
        e.Handled = true;
        if (Palette.IsVisible) ClosePalette();
        else OpenPalette();
    }

    void OpenPalette()
    {
        Palette.IsVisible = true;
        PaletteInput.Text = "";
        FilterPalette();
        PaletteInput.Focus();
    }

    void ClosePalette(bool focusEditor = true)
    {
        if (!Palette.IsVisible) return;
        Palette.IsVisible = false;
        if (focusEditor) Editor.Focus();
    }

    void FilterPalette()
    {
        var query = PaletteInput.Text?.Trim() ?? "";
        _shown = _commands.Where(c => c.Title().Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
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
        if (PaletteList.SelectedIndex is var i && (i < 0 || i >= _shown.Count)) return;
        var command = _shown[i];
        ClosePalette();
        command.Run();
        Add($"── palette: {command.Title()}");
    }

    void ToggleLog()
    {
        var show = !LogPanel.IsVisible;
        var columns = Layout.ColumnDefinitions;
        if (!show) _logWidth = columns[2].Width; // keep what the splitter left
        LogPanel.IsVisible = LogSplitter.IsVisible = show;
        columns[1].Width = new GridLength(show ? 4 : 0);
        columns[2].Width = show ? _logWidth : new GridLength(0);
    }
}
