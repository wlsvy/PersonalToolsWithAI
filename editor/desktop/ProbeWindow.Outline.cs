using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using EditorCore;

namespace EditorDesktop;

/// Table-of-contents panel (right pane): the markdown headings of the current file, indented by level.
/// The heading the caret is under gets the "current" look (accent bar + soft fill); clicking one moves the caret there.
public partial class ProbeWindow
{
    List<Heading> _headings = [];
    readonly List<Border> _tocRows = [];
    int _currentHeading = -1;
    DispatcherTimer? _tocRefresh, _tocFollow;

    void InitOutline()
    {
        ActualThemeVariantChanged += (_, _) => TintSticky();
        _tocRefresh = Debounce(TimeSpan.FromMilliseconds(400), () => RefreshOutline());
        _tocFollow = Debounce(TimeSpan.FromMilliseconds(120), FollowHeading);
        Editor.TextChanged += (_, _) => Restart(_tocRefresh);
        Editor.DocumentChanged += (_, _) => RefreshOutline();
        Editor.TextArea.Caret.PositionChanged += (_, _) => Restart(_tocFollow);
        _stickyRefresh = Debounce(TimeSpan.FromMilliseconds(400), () => RefreshSticky(recompute: true));
        Editor.TextChanged += (_, _) => Restart(_stickyRefresh);
        Editor.DocumentChanged += (_, _) => RefreshSticky(recompute: true);
        Editor.TextArea.TextView.ScrollOffsetChanged += (_, _) => RefreshSticky(recompute: false);
    }

    // ---- sticky scroll
    bool _sticky = true;
    List<Heading> _stickyHeadings = [], _stickyShown = [];
    DispatcherTimer? _stickyRefresh;

    void ToggleSticky()
    {
        _sticky = !_sticky;
        RefreshSticky(recompute: true);
        Toast(_sticky ? "스티키 스크롤 켜짐" : "스티키 스크롤 꺼짐");
    }

    /// recompute: re-read the headings (text changed / buffer switched); scrolling only re-picks the chain.
    /// ponytail: the first visible line is measured without the bar's own height, so the top line under the bar can be one pinned row off.
    void RefreshSticky(bool recompute)
    {
        if (_current is null) return;
        if (recompute) _stickyHeadings = _sticky && IsMarkdown(_current) ? MarkdownOutline.Find(Editor.Document.Text) : [];
        var view = Editor.TextArea.TextView;
        // The scroll event fires while a buffer swaps documents: the Document property is already the new one but the view's
        // internals are not, and GetDocumentLineByVisualTop throws. DocumentChanged refreshes right after the swap.
        int top;
        try { top = view.GetDocumentLineByVisualTop(view.ScrollOffset.Y)?.LineNumber ?? 1; }
        catch (InvalidOperationException) { return; }
        var chain = _sticky && !Dashboard.IsVisible ? MarkdownOutline.Sticky(_stickyHeadings, top) : [];
        if (chain.SequenceEqual(_stickyShown) && !recompute) return;
        _stickyShown = chain;
        StickyBar.IsVisible = chain.Count > 0;
        StickyList.Children.Clear();
        var brush = this.TryFindResource("MdHeading", ActualThemeVariant, out var b) && b is IBrush hb ? hb : Brushes.SteelBlue;
        for (var i = 0; i < chain.Count; i++)
        {
            var h = chain[i];
            var row = new Border
            {
                Padding = new Thickness(46 + i * 14, 3, 8, 3), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand), Background = Brushes.Transparent,
                Child = new TextBlock { Text = h.Title, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = brush, TextTrimming = TextTrimming.CharacterEllipsis },
            };
            var line = h.Line;
            row.Tapped += (_, _) => GoToLine(line);
            StickyList.Children.Add(row);
        }
    }

    void RefreshOutline(bool force = false)
    {
        if (!TocPanel.IsVisible || _current is null) return;
        var headings = IsMarkdown(_current) ? MarkdownOutline.Find(Editor.Document.Text) : [];
        if (!force && headings.SequenceEqual(_headings))
        {
            FollowHeading();
            return;
        }
        _headings = headings;
        _tocRows.Clear();
        TocList.Children.Clear();
        _currentHeading = -1;
        var muted = this.TryFindResource("Muted", ActualThemeVariant, out var m) && m is IBrush mb ? mb : Brushes.Gray;
        TocTitle.Inlines = [new Avalonia.Controls.Documents.Run("Contents")];
        TocTitle.Inlines.Add(new Avalonia.Controls.Documents.Run(headings.Count > 0 ? $"   {headings.Count}개" : "") { Foreground = muted, FontSize = 12, FontWeight = FontWeight.Medium });
        if (headings.Count == 0)
        {
            TocList.Children.Add(new TextBlock
            {
                Text = IsMarkdown(_current) ? "이 파일에는 제목(#)이 없어요" : "마크다운 파일에서만 목차를 보여 줘요",
                Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 4),
            });
            return;
        }
        var top = headings.Min(h => h.Level); // indent relative to the shallowest level in the file
        foreach (var h in headings)
        {
            var text = new TextBlock
            {
                Text = h.Title, FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis,
                FontWeight = FontWeight.Normal,
            };
            ToolTip.SetTip(text, h.Title);
            // Chunking aid: a line above every top-level heading except the first.
            if (h.Level == top && h != headings[0])
                TocList.Children.Add(new Border { Classes = { "divider" }, Height = 1, Margin = new Thickness(4, 8) });
            var row = new Border { Classes = { "tocRow" }, Margin = new Thickness((h.Level - top) * 14, 0, 0, 0), Child = new DockPanel { Children = { Marker(h.Level - top, muted), text } } };
            var line = h.Line;
            row.Tapped += (_, _) => GoToLine(line);
            _tocRows.Add(row);
            TocList.Children.Add(row);
        }
        FollowHeading();
    }

    /// Decoration in front of each heading: a solid diamond for the top level, hollow for the next, a dot below.
    static TextBlock Marker(int depth, IBrush muted)
    {
        var marker = new TextBlock
        {
            Text = depth switch { 0 => "◆", 1 => "◇", _ => "•" },
            FontSize = depth == 0 ? 10 : 11, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Foreground = depth == 0 ? Brushes.DarkOrange : muted,
        };
        DockPanel.SetDock(marker, Dock.Left);
        return marker;
    }

    void FollowHeading()
    {
        if (!TocPanel.IsVisible || _tocRows.Count == 0) return;
        var index = MarkdownOutline.Current(_headings, Editor.TextArea.Caret.Line);
        if (index == _currentHeading) return;
        if (_currentHeading >= 0 && _currentHeading < _tocRows.Count) _tocRows[_currentHeading].Classes.Remove("current");
        _currentHeading = index;
        if (index < 0) return;
        _tocRows[index].Classes.Add("current");
        Dispatcher.UIThread.Post(() => _tocRows[index].BringIntoView(), DispatcherPriority.Background);
    }
}
