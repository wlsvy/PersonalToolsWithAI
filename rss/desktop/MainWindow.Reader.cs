using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RssDesktop;

partial class MainWindow
{
    async void OnEntrySelected(object? sender, SelectionChangedEventArgs e)
    {
        // Show the item just clicked; Ctrl/Shift-clicks that only remove items keep the reader as is.
        if (_api == null || e.AddedItems.Count == 0 || e.AddedItems[e.AddedItems.Count - 1] is not EntryItem item) return;
        await Run(async () =>
        {
            if (GridMode)
            {
                if (SelectedEntries.Count == 1) await SetRead([item], true);
                return;
            }
            var full = await _api.Entry(item.Dto.Id);
            _current = item;
            EntryFeed.Text = item.FeedTitle.ToUpperInvariant();
            EntryTitle.Text = item.Title;
            EntryMeta.Text = string.Join(" · ", new[] { full.Author, item.Meta.Split(" · ")[^1] }.Where(s => s != ""));
            var site = Sites.For(full);
            var body = site?.IgnoreFeedBody == true ? "" : Html.ToText(full.Content ?? "");
            SetBody(_readerText = body);
            ShowComments(site?.Comments != null);
            // Representative image above the text, decoded larger than the list thumbnail.
            EntryImage.Source = null;
            EntryImage.IsVisible = item.Dto.Image != "";
            if (item.Dto.Image != "")
            {
                var bmp = await Thumbs.Get(item.Dto.Image, 1400);
                if (_current == item) EntryImage.Source = bmp;
            }
            OpenButton.IsEnabled = CopyButton.IsEnabled = full.Url != "";
            UpdateStarButton();
            ReaderEmpty.IsVisible = false;
            Reader.IsVisible = true;
            BodyScroll.Offset = default;
            CommentsScroll.Offset = default;
            // Picking several (to open them together) shouldn't mark each one read on the way.
            if (SelectedEntries.Count == 1) await SetRead([item], true);
            ShowCachedAi(item);
            await Task.WhenAll(AppendArticle(item, full, site, body), LoadComments(item, full, site));
        });
    }

    // Feed bodies shorter than this (text chars) get the linked page's text below them (folo.nvim thin_chars).
    const int ThinChars = 200;
    /// Reader text (feed body + fetched article) handed to the summary.
    string _readerText = "";

    async Task AppendArticle(EntryItem item, EntryDto full, SiteOverride? site, string body)
    {
        if (body.Length >= ThinChars || full.Url == "" || site?.NoArticle?.Invoke(full) == true)
        {
            if (body == "" && item.Dto.Image == "" && site?.Comments == null) SetBody("(본문 없음 — 링크 열기로 확인하세요)");
            return;
        }
        SetBody(Join(body, "원문을 불러오는 중…"));
        string article;
        try { article = Html.ToText(await _api!.Article(item.Dto.Id)); }
        catch (Exception e) { article = "(원문을 가져오지 못했습니다: " + e.Message + ")"; }
        if (_current != item) return;
        _readerText = Join(body, article == "" ? "(원문에서 본문을 찾지 못했습니다)" : article);
        SetBody(_readerText);
    }

    /// Entries whose highlight was turned off with H this session; saved highlights show by default.
    readonly HashSet<long> _highlightOff = [];
    readonly HashSet<long> _highlighting = [];
    bool _highlighted;

    /// Reader text, painted with the current entry's saved highlight. Text is set first so EntryBody.Text
    /// (hop, selection) keeps the same string the runs spell out.
    void SetBody(string text)
    {
        EntryBody.Text = text;
        _highlighted = false;
        if (_current is not { } item || _highlightOff.Contains(item.Dto.Id)
            || Summarizer.Cached(item.Dto.Id, Summarizer.Highlight) is not { } lines) return;
        var ranges = Highlight.Ranges(text, lines);
        if (ranges.Count == 0) return;
        EntryBody.Inlines = Highlight.Runs(text, ranges);
        _highlighted = true;
    }

    /// H: paint the key sentences (claude picks them once, then they're cached), or take the paint off.
    async Task ToggleHighlight()
    {
        if (_current is not { } item || !Reader.IsVisible) return;
        var id = item.Dto.Id;
        if (_highlighted)
        {
            _highlightOff.Add(id);
            SetBody(EntryBody.Text ?? "");
            return;
        }
        _highlightOff.Remove(id);
        if (Summarizer.Cached(id, Summarizer.Highlight) == null)
        {
            if (!_highlighting.Add(id)) return;
            Status.Text = $"{Summarizer.Label(Summarizer.Agent)}가 형광펜 칠할 문장을 고르는 중…";
            try
            {
                // ponytail: picks from what's loaded now; pressed before the article arrives, it sees the feed body only.
                await Summarizer.Run(Summarizer.Highlight, id, item.Dto.Url, $"# {item.Title}\n\n{_readerText}");
            }
            catch (Exception ex)
            {
                if (_current == item) Status.Text = "형광펜을 칠하지 못했습니다: " + ex.Message;
                return;
            }
            finally { _highlighting.Remove(id); }
        }
        if (_current != item) return;
        SetBody(EntryBody.Text ?? "");
        Status.Text = _highlighted ? "" : "고른 문장을 본문에서 찾지 못했습니다.";
    }

    /// yh: the whole body, highlights in **bold**; null when nothing is painted.
    string? HighlightedMarkdown() =>
        _highlighted && _current is { } item && Summarizer.Cached(item.Dto.Id, Summarizer.Highlight) is { } lines
            && EntryBody.Text is { } text ? Highlight.Markdown(text, Highlight.Ranges(text, lines)) : null;

    static string Join(string a, string b) => a == "" ? b : a + "\n\n" + b;

    void ShowComments(bool on)
    {
        BodyView.RowDefinitions[2].Height = on ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        CommentsSplitter.IsVisible = CommentsScroll.IsVisible = on;
        SetComments([]);
    }

    async Task LoadComments(EntryItem item, EntryDto full, SiteOverride? site)
    {
        if (site?.Comments == null) return;
        CommentsTitle.Text = site.Name.ToUpperInvariant() + " 댓글";
        SetComments(["댓글을 불러오는 중…"]);
        List<string> blocks;
        try { blocks = await site.Comments(full); }
        catch (Exception e) { blocks = ["(댓글을 가져오지 못했습니다: " + e.Message + ")"]; }
        if (_current == item) SetComments(blocks);
    }

    // One SelectableTextBlock per comment: a drag re-hit-tests only its own block (selection can't span comments).
    void SetComments(IEnumerable<string> blocks)
    {
        CommentsList.Children.Clear();
        foreach (var b in blocks)
            CommentsList.Children.Add(new SelectableTextBlock { Text = b, TextWrapping = TextWrapping.Wrap, FontSize = 14, LineHeight = 22 });
    }

    /// Claude panel on the right of the article: summary and translation. Opened by S / t, closed by Esc.
    // Width the user dragged the panel to; kept across S / t and Esc for this session.
    double _aiWidth = 380;

    void ShowAiPanel(bool on)
    {
        var col = ReaderSplit.ColumnDefinitions[2];
        if (SummaryView.IsVisible && col.ActualWidth > 0) _aiWidth = col.ActualWidth;
        col.Width = on ? new GridLength(_aiWidth) : new GridLength(0);
        SummarySplitter.IsVisible = SummaryView.IsVisible = on;
    }

    readonly Dictionary<string, EntryItem> _aiRunning = [];

    static string Working(string kind) =>
        $"{Summarizer.Label(Summarizer.Agent)}가 " + (kind == Summarizer.Summary ? "요약하는 중… (보통 10~30초)" : "번역하는 중… (글이 길면 몇 분 걸립니다)");

    void SetAiText(string kind, string text)
    {
        var (block, section, spinner) = kind == Summarizer.Summary
            ? (SummaryText, SummarySection, SummarySpinner) : (TranslationText, TranslationSection, TranslationSpinner);
        block.Inlines = Highlight.Bold(text);
        section.IsVisible = text != "";
        spinner.IsVisible = text == Working(kind);
    }

    /// Fills the panel for a newly shown entry from saved results; switching entries never starts claude by itself.
    void ShowCachedAi(EntryItem item)
    {
        foreach (var kind in Summarizer.Kinds)
            SetAiText(kind, Summarizer.Cached(item.Dto.Id, kind) ?? (_aiRunning.GetValueOrDefault(kind) == item ? Working(kind) : ""));
        ShowAsks(item);
    }

    async Task RunAi(string kind)
    {
        if (_current is not { } item) return;
        ShowAiPanel(true);
        if (_aiRunning.GetValueOrDefault(kind) == item) return;
        if (Summarizer.Cached(item.Dto.Id, kind) is { } cached)
        {
            SetAiText(kind, cached);
            return;
        }
        _aiRunning[kind] = item;
        SetAiText(kind, Working(kind));
        try
        {
            // ponytail: only **bold** is rendered (SetAiText); headings and bullets stay as plain text.
            var text = await Summarizer.Run(kind, item.Dto.Id, item.Dto.Url, $"# {item.Title}\n\n{item.Dto.Url}\n\n{_readerText}");
            if (_current == item) SetAiText(kind, text);
        }
        catch (Exception ex)
        {
            if (_current == item) SetAiText(kind, (kind == Summarizer.Summary ? "요약" : "번역") + "하지 못했습니다: " + ex.Message);
        }
        finally
        {
            if (_aiRunning.GetValueOrDefault(kind) == item) _aiRunning.Remove(kind);
        }
    }

    /// KeySymbol with Shift applied: Avalonia on macOS reports Shift+S as "s", so S (summary) read as s (star).
    static string? ShiftedSymbol(KeyEventArgs e) =>
        e.KeyModifiers == KeyModifiers.Shift && e.KeySymbol is [>= 'a' and <= 'z'] ? e.KeySymbol.ToUpperInvariant() : e.KeySymbol;
}
