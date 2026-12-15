using Avalonia.Controls;

namespace EditorDesktop;

/// Pane widths: the buffer tab and the right pane are resized with the splitters (they light up on hover). The widths,
/// what the right pane shows (images / debug log / nothing) and whether the buffer tab is folded to its icon rail
/// (Space e) are remembered in settings.json (saved on Closed, together with the session).
public partial class ProbeWindow
{
    const int SidebarColumn = 0, RightSplitterColumn = 3, RightColumn = 4;
    const double SidebarMin = 140, RightMin = 220, RailWidth = 44;
    public const string RightImages = "images", RightLog = "log", RightToc = "toc", RightNone = "none";
    double _rightWidth = 480, _sidebarWidth = 280;
    bool _sidebarFolded;
    string _rightPanel = RightImages;

    void InitLayout()
    {
        var columns = Layout.ColumnDefinitions;
        columns[2].MinWidth = 240; // the editor
        if (_settings.SidebarWidth is { } sidebar) _sidebarWidth = Math.Max(SidebarMin, sidebar);
        if (_settings.LogWidth is { } right) _rightWidth = Math.Max(RightMin, right);
        SetSidebarFolded(_settings.SidebarFolded ?? false);
        Editor.ShowLineNumbers = _settings.LineNumbers ?? true;
        _sticky = _settings.StickyScroll ?? true;
        // E23: the image panel is the default; an unknown value falls back to it too.
        SetRightPanel(_settings.RightPanel is RightLog or RightToc or RightNone ? _settings.RightPanel : RightImages);
        Closed += (_, _) =>
        {
            if (!_sidebarFolded) _sidebarWidth = columns[SidebarColumn].ActualWidth;
            _settings.SidebarWidth = _sidebarWidth;
            _settings.SidebarFolded = _sidebarFolded;
            _settings.LineNumbers = Editor.ShowLineNumbers;
            _settings.StickyScroll = _sticky;
            if (_rightPanel != RightNone) _rightWidth = columns[RightColumn].ActualWidth;
            _settings.LogWidth = _rightWidth;
            _settings.RightPanel = _rightPanel;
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

    /// Folded = a narrow rail with one icon per buffer (tooltip = name); the tree, its heading and the splitter go away.
    void SetSidebarFolded(bool fold)
    {
        _sidebarFolded = fold;
        var column = Layout.ColumnDefinitions[SidebarColumn];
        column.MinWidth = fold ? 0 : SidebarMin;
        column.Width = new GridLength(fold ? RailWidth : _sidebarWidth);
        BufferList.IsVisible = SidebarTitle.IsVisible = SidebarSplitter.IsVisible = !fold;
        BufferRail.IsVisible = fold;
    }

    /// Picking what is already shown closes the right pane, so the same command toggles.
    void ToggleRightPanel(string kind) => SetRightPanel(_rightPanel == kind ? RightNone : kind);

    void SetRightPanel(string kind)
    {
        var columns = Layout.ColumnDefinitions;
        if (_rightPanel != RightNone && columns[RightColumn].ActualWidth > 0) _rightWidth = columns[RightColumn].ActualWidth; // keep what the splitter left
        _rightPanel = kind;
        var show = kind != RightNone;
        LogPanel.IsVisible = kind == RightLog;
        ImagePanel.IsVisible = kind == RightImages;
        TocPanel.IsVisible = kind == RightToc;
        LogSplitter.IsVisible = LogDivider.IsVisible = show;
        columns[RightSplitterColumn].Width = new GridLength(show ? 1 : 0);
        // MinWidth would keep a hidden column open, so it only applies while shown.
        columns[RightColumn].MinWidth = show ? RightMin : 0;
        columns[RightColumn].Width = new GridLength(show ? _rightWidth : 0);
        if (kind == RightImages) RefreshImages(force: true);
        if (kind == RightToc) RefreshOutline(force: true);
    }
}
