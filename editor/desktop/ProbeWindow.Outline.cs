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
        _tocRefresh = Debounce(TimeSpan.FromMilliseconds(400), () => RefreshOutline());
        _tocFollow = Debounce(TimeSpan.FromMilliseconds(120), FollowHeading);
        Editor.TextChanged += (_, _) => Restart(_tocRefresh);
        Editor.DocumentChanged += (_, _) => RefreshOutline();
        Editor.TextArea.Caret.PositionChanged += (_, _) => Restart(_tocFollow);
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
                FontWeight = h.Level == top ? FontWeight.Bold : FontWeight.SemiBold,
            };
            ToolTip.SetTip(text, h.Title);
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
