using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using EditorCore;

namespace EditorDesktop;

/// Image panel (E23, editor/docs/images.md): the web images linked in the current markdown file, listed top to bottom.
/// The image whose link line is nearest the caret is highlighted and scrolled to the middle; tapping one moves the caret there.
public partial class ProbeWindow
{
    readonly ImageCache _imageCache = new(new ImageCache.Options());
    IReadOnlyList<ImageLink> _imageLinks = [];
    readonly List<Border> _imageRows = [];
    int _currentImage = -1;
    DispatcherTimer? _imageRefresh, _imageFollow;

    void InitImages()
    {
        _imageRefresh = Debounce(TimeSpan.FromMilliseconds(400), () => RefreshImages());
        _imageFollow = Debounce(TimeSpan.FromMilliseconds(120), FollowCaret);
        Editor.TextChanged += (_, _) => Restart(_imageRefresh);
        Editor.DocumentChanged += (_, _) => RefreshImages(); // buffer switch: no wait
        Editor.TextArea.Caret.PositionChanged += (_, _) => Restart(_imageFollow);
    }

    static DispatcherTimer Debounce(TimeSpan delay, Action run)
    {
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            run();
        };
        return timer;
    }

    static void Restart(DispatcherTimer? timer)
    {
        timer?.Stop();
        timer?.Start();
    }

    static bool IsMarkdown(EditorBuffer buffer) =>
        buffer.Path is not { } p || Path.GetExtension(p).ToLowerInvariant() is ".md" or ".markdown";

    /// Rebuilds the rows when the file's links changed (or force); unchanged links only re-follow the caret.
    void RefreshImages(bool force = false)
    {
        if (!ImagePanel.IsVisible || _current is null) return; // hidden → nothing is downloaded
        var links = IsMarkdown(_current)
            ? MarkdownImages.Find(Editor.Document.Text).Where(l => MarkdownImages.IsWeb(l.Url)).ToList()
            : [];
        if (!force && links.SequenceEqual(_imageLinks))
        {
            FollowCaret();
            return;
        }
        _imageLinks = links;
        _imageRows.Clear();
        ImageList.Children.Clear();
        _currentImage = -1;
        _imageCache.SetShown(links.Select(l => l.Url));
        var muted = this.TryFindResource("Muted", ActualThemeVariant, out var m) && m is IBrush mb ? mb : Brushes.Gray;
        ImageTitle.Inlines = [new Avalonia.Controls.Documents.Run("Images")];
        ImageTitle.Inlines.Add(new Avalonia.Controls.Documents.Run(links.Count > 0 ? $"   {links.Count}개" : "") { Foreground = muted, FontSize = 12, FontWeight = FontWeight.Medium });
        if (links.Count == 0)
        {
            ImageList.Children.Add(new TextBlock
            {
                Text = IsMarkdown(_current) ? "이 파일에는 웹 이미지 링크가 없어요" : "마크다운 파일에서만 이미지를 보여 줘요",
                Foreground = muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 4),
            });
            return;
        }
        foreach (var link in links)
        {
            var body = new ContentControl { Content = new TextBlock { Text = "불러오는 중…", Foreground = muted, Margin = new Thickness(0, 12) } };
            var caption = new TextBlock
            {
                Text = $"{(link.Alt.Length > 0 ? link.Alt + " · " : "")}줄 {link.Line}",
                Foreground = muted, FontSize = 11, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis,
            };
            ToolTip.SetTip(caption, link.Url);
            var row = new Border { Classes = { "imageRow" }, Child = new StackPanel { Children = { body, caption } } };
            var line = link.Line;
            row.Tapped += (_, _) => GoToLine(line);
            _imageRows.Add(row);
            ImageList.Children.Add(row);
            LoadImage(row, body, link.Url);
        }
        FollowCaret();
    }

    async void LoadImage(Border row, ContentControl body, string url)
    {
        var result = await _imageCache.Get(url);
        if (!_imageRows.Contains(row)) return; // the list was rebuilt meanwhile
        body.Content = result.Bitmap is { } bitmap
            ? new Image { Source = bitmap, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, MaxHeight = 480, HorizontalAlignment = HorizontalAlignment.Left }
            : new TextBlock { Text = $"불러오지 못했어요: {result.Error}", Foreground = Brushes.IndianRed, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8) };
        if (_imageRows.IndexOf(row) == _currentImage) CenterLater(row); // its height just changed
        else if (_currentImage >= 0) CenterLater(_imageRows[_currentImage]); // rows above it grew
    }

    void FollowCaret()
    {
        if (!ImagePanel.IsVisible || _imageRows.Count == 0) return;
        var index = MarkdownImages.Nearest(_imageLinks, Editor.TextArea.Caret.Line);
        if (index != _currentImage)
        {
            if (_currentImage >= 0 && _currentImage < _imageRows.Count) _imageRows[_currentImage].Classes.Remove("current");
            _currentImage = index;
            _imageRows[index].Classes.Add("current");
        }
        CenterLater(_imageRows[index]);
    }

    /// After layout, scroll so the row's middle sits at the viewport's middle (clamped to the ends).
    void CenterLater(Border row) => Dispatcher.UIThread.Post(() =>
    {
        var middle = ImageList.Bounds.Y + row.Bounds.Y + row.Bounds.Height / 2;
        var max = Math.Max(0, ImageScroll.Extent.Height - ImageScroll.Viewport.Height);
        ImageScroll.Offset = new Vector(0, Math.Clamp(middle - ImageScroll.Viewport.Height / 2, 0, max));
    }, DispatcherPriority.Background);

    void GoToLine(int line)
    {
        HideDashboard();
        var document = Editor.Document;
        Editor.CaretOffset = document.GetLineByNumber(Math.Clamp(line, 1, document.LineCount)).Offset;
        Editor.TextArea.Caret.BringCaretToView();
        CenterCaret();
        // Line heights below the viewport are estimates until measured; re-center once they settle.
        Dispatcher.UIThread.Post(CenterCaret, DispatcherPriority.Background);
        Editor.TextArea.Focus();
    }

    /// Scrolls so the caret line sits mid-viewport (near the file's start/end the scroll clamps, so it can't be centered there).
    void CenterCaret()
    {
        var view = Editor.TextArea.TextView;
        var line = Editor.TextArea.Caret.Line;
        if (line < 1 || line > Editor.Document.LineCount) return;
        view.EnsureVisualLines();
        var top = view.GetVisualTopByDocumentLine(line);
        var height = view.GetVisualLine(line)?.Height ?? view.DefaultLineHeight;
        var y = Math.Clamp(top - (view.Bounds.Height - height) / 2, 0, Math.Max(0, view.DocumentHeight - view.Bounds.Height));
        // Same route as HalfPage in AvaloniaEditBuffer: set the view's own offset, not the template ScrollViewer's.
        ((Avalonia.Controls.Primitives.IScrollable)view).Offset = new Vector(view.ScrollOffset.X, y);
    }
}
