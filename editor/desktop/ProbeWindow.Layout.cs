using Avalonia.Controls;

namespace EditorDesktop;

/// Pane widths: the buffer tab and the log are resized with the splitters (they light up on hover) and the widths,
/// plus whether the log is shown, are remembered in settings.json.
public partial class ProbeWindow
{
    const int SidebarColumn = 0, LogSplitterColumn = 3, LogColumn = 4;
    const double SidebarMin = 140, LogMin = 220;
    double _logWidth = 480;

    void InitLayout()
    {
        var columns = Layout.ColumnDefinitions;
        columns[SidebarColumn].MinWidth = SidebarMin;
        columns[2].MinWidth = 240; // the editor
        if (_settings.SidebarWidth is { } sidebar) columns[SidebarColumn].Width = new GridLength(Math.Max(SidebarMin, sidebar));
        if (_settings.LogWidth is { } log) _logWidth = Math.Max(LogMin, log);
        SetLogVisible(_settings.LogVisible ?? true);
        Closed += (_, _) =>
        {
            _settings.SidebarWidth = columns[SidebarColumn].ActualWidth;
            if (LogPanel.IsVisible) _logWidth = columns[LogColumn].ActualWidth;
            _settings.LogWidth = _logWidth;
            _settings.LogVisible = LogPanel.IsVisible;
            try { _settings.Save(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // widths are a convenience
        };
    }

    void ToggleLog()
    {
        if (LogPanel.IsVisible) _logWidth = Layout.ColumnDefinitions[LogColumn].ActualWidth; // keep what the splitter left
        SetLogVisible(!LogPanel.IsVisible);
    }

    void SetLogVisible(bool show)
    {
        var columns = Layout.ColumnDefinitions;
        LogPanel.IsVisible = LogSplitter.IsVisible = show;
        columns[LogSplitterColumn].Width = new GridLength(show ? 4 : 0);
        // MinWidth would keep a hidden column open, so it only applies while shown.
        columns[LogColumn].MinWidth = show ? LogMin : 0;
        columns[LogColumn].Width = new GridLength(show ? _logWidth : 0);
    }
}
