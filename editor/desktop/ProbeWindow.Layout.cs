using Avalonia.Controls;

namespace EditorDesktop;

/// Pane widths: the buffer tab and the log are resized with the splitters (they light up on hover) and the widths,
/// plus whether the log is shown and whether the buffer tab is folded to its icon rail (Space e), are remembered in
/// settings.json (saved on Closed, together with the session).
public partial class ProbeWindow
{
    const int SidebarColumn = 0, LogSplitterColumn = 3, LogColumn = 4;
    const double SidebarMin = 140, LogMin = 220, RailWidth = 44;
    double _logWidth = 480, _sidebarWidth = 280;
    bool _sidebarFolded;

    void InitLayout()
    {
        var columns = Layout.ColumnDefinitions;
        columns[2].MinWidth = 240; // the editor
        if (_settings.SidebarWidth is { } sidebar) _sidebarWidth = Math.Max(SidebarMin, sidebar);
        if (_settings.LogWidth is { } log) _logWidth = Math.Max(LogMin, log);
        SetSidebarFolded(_settings.SidebarFolded ?? false);
        SetLogVisible(_settings.LogVisible ?? true);
        Closed += (_, _) =>
        {
            if (!_sidebarFolded) _sidebarWidth = columns[SidebarColumn].ActualWidth;
            _settings.SidebarWidth = _sidebarWidth;
            _settings.SidebarFolded = _sidebarFolded;
            if (LogPanel.IsVisible) _logWidth = columns[LogColumn].ActualWidth;
            _settings.LogWidth = _logWidth;
            _settings.LogVisible = LogPanel.IsVisible;
            SaveSession(); // final carets
            try { _settings.Save(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // widths and carets are a convenience
        };
    }

    void ToggleSidebar()
    {
        if (!_sidebarFolded) _sidebarWidth = Layout.ColumnDefinitions[SidebarColumn].ActualWidth; // keep what the splitter left
        SetSidebarFolded(!_sidebarFolded);
    }

    /// Folded = a narrow rail with one icon per buffer (tooltip = name); the tree, its name tag and the splitter go away.
    void SetSidebarFolded(bool fold)
    {
        _sidebarFolded = fold;
        var column = Layout.ColumnDefinitions[SidebarColumn];
        column.MinWidth = fold ? 0 : SidebarMin;
        column.Width = new GridLength(fold ? RailWidth : _sidebarWidth);
        BufferList.IsVisible = SidebarTitle.IsVisible =SidebarSplitter.IsVisible = !fold;
        BufferRail.IsVisible = fold;
    }

    void ToggleLog()
    {
        if (LogPanel.IsVisible) _logWidth = Layout.ColumnDefinitions[LogColumn].ActualWidth; // keep what the splitter left
        SetLogVisible(!LogPanel.IsVisible);
    }

    void SetLogVisible(bool show)
    {
        var columns = Layout.ColumnDefinitions;
        LogPanel.IsVisible = LogSplitter.IsVisible = LogDivider.IsVisible = show;
        columns[LogSplitterColumn].Width = new GridLength(show ? 1 : 0);
        // MinWidth would keep a hidden column open, so it only applies while shown.
        columns[LogColumn].MinWidth = show ? LogMin : 0;
        columns[LogColumn].Width = new GridLength(show ? _logWidth : 0);
    }
}
