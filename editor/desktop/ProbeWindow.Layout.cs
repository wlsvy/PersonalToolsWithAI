using Avalonia.Controls;
using Avalonia.Threading;

namespace EditorDesktop;

/// Pane widths: the buffer tab, the right reference pane (images / contents / log) and the separate far-right Agent Chat pane
/// are resized independently with splitters (they light up on hover). Widths and visibility are persisted in settings.json.
public partial class ProbeWindow
{
    const int SidebarColumn = 0, RightSplitterColumn = 3, RightColumn = 4;
    const int ChatWorkspaceColumn = 0, ChatSplitterColumn = 1, ChatColumn = 2;
    const double SidebarMin = 140, RightMin = 220, ChatMin = 280, WorkspaceMin = 320, RailWidth = 44;
    public const string RightImages = "images", RightLog = "log", RightToc = "toc", RightNone = "none";
    double _rightWidth = 480, _sidebarWidth = 280, _chatWidth = 420;
    bool _sidebarFolded, _chatVisible;
    string _rightPanel = RightImages;

    void InitLayout()
    {
        var columns = Layout.ColumnDefinitions;
        columns[2].MinWidth = 240; // the editor
        // The right pane would otherwise keep its full width when the window is narrow and spill over the chat pane.
        Layout.SizeChanged += (_, _) => FitRight();
        LogSplitter.DragCompleted += (_, _) => { if (_rightPanel != RightNone) _rightWidth = columns[RightColumn].ActualWidth; };
        ChatLayout.ColumnDefinitions[ChatWorkspaceColumn].MinWidth = WorkspaceMin;
        if (_settings.SidebarWidth is { } sidebar) _sidebarWidth = Math.Max(SidebarMin, sidebar);
        if (_settings.LogWidth is { } right) _rightWidth = Math.Max(RightMin, right);
        if (_settings.ChatWidth is { } chat) _chatWidth = Math.Max(ChatMin, chat);
        SetSidebarFolded(_settings.SidebarFolded ?? false);
        Editor.ShowLineNumbers = _settings.LineNumbers ?? true;
        _sticky = _settings.StickyScroll ?? true;
        // E23: the image panel is the default; an unknown value falls back to it too.
        SetRightPanel(_settings.RightPanel is RightLog or RightToc or RightNone ? _settings.RightPanel : RightImages);
        SetChatVisible(_settings.ChatVisible ?? false);
        Closed += (_, _) =>
        {
            if (!_sidebarFolded) _sidebarWidth = columns[SidebarColumn].ActualWidth;
            _settings.SidebarWidth = _sidebarWidth;
            _settings.SidebarFolded = _sidebarFolded;
            _settings.LineNumbers = Editor.ShowLineNumbers;
            _settings.StickyScroll = _sticky;
            _settings.LogWidth = _rightWidth;
            _settings.RightPanel = _rightPanel;
            var chatColumns = ChatLayout.ColumnDefinitions;
            if (_chatVisible && chatColumns[ChatColumn].ActualWidth > 0) _chatWidth = chatColumns[ChatColumn].ActualWidth;
            _settings.ChatWidth = _chatWidth;
            _settings.ChatVisible = _chatVisible;
            SaveSession(); // final carets and chat threads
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
        FitRight();
        if (kind == RightImages) RefreshImages(force: true);
        if (kind == RightToc) RefreshOutline(force: true);
    }

    /// Shrinks the right pane to what is left of the workspace after the buffer tab and the editor's minimum (back up to its own width when there is room).
    void FitRight()
    {
        if (_rightPanel == RightNone || Layout.Bounds.Width <= 0) return;
        var columns = Layout.ColumnDefinitions;
        var room = Layout.Bounds.Width - columns[SidebarColumn].ActualWidth - 2 - columns[2].MinWidth;
        var width = Math.Min(_rightWidth, Math.Max(0, room));
        columns[RightColumn].MinWidth = Math.Min(RightMin, width);
        columns[RightColumn].Width = new GridLength(width);
    }

    void ToggleChatPanel() => SetChatVisible(!_chatVisible, focusInput: !_chatVisible);

    void FocusOrOpenChat()
    {
        if (!_chatVisible) SetChatVisible(true, focusInput: true);
        else Dispatcher.UIThread.Post(() => ChatInput.Focus(), DispatcherPriority.Input);
    }

    void SetChatVisible(bool show, bool focusInput = false)
    {
        var columns = ChatLayout.ColumnDefinitions;
        if (_chatVisible && columns[ChatColumn].ActualWidth > 0) _chatWidth = columns[ChatColumn].ActualWidth;
        _chatVisible = show;
        ChatPanel.IsVisible = ChatSplitter.IsVisible = ChatDivider.IsVisible = show;
        columns[ChatSplitterColumn].Width = new GridLength(show ? 1 : 0);
        columns[ChatColumn].MinWidth = show ? ChatMin : 0;
        columns[ChatColumn].Width = new GridLength(show ? _chatWidth : 0);
        if (show)
        {
            RenderChat();
            if (focusInput) Dispatcher.UIThread.Post(() => ChatInput.Focus(), DispatcherPriority.Input);
        }
        else if (ChatInput.IsFocused)
        {
            Editor.TextArea.Focus();
        }
    }
}
