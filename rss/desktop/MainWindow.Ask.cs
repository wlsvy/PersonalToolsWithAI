using Avalonia.Controls;

namespace RssDesktop;

/// Ask Claude about selected text (R64): `a` runs the first snippet of rss/snippets.md on the body/comment selection,
/// `A` lists the snippets in the palette (typing something that isn't one asks it as is). Answers stack in the
/// Claude panel per entry; each question carries the article, its saved summary and the entry's earlier Q&A.
/// `gc` copies that context to the clipboard and opens claude.ai to keep talking there.
partial class MainWindow
{
    sealed class Qa(string q)
    {
        public string Q = q;
        public string? A;
        public bool Failed;
    }

    // ponytail: kept in memory only (gone on restart); cache like summaries if old answers are worth keeping.
    readonly Dictionary<string, List<Qa>> _asks = [];

    static string AskKey(EntryItem item) => Summarizer.Profile + "/" + item.Dto.Id; // ids restart per profile

    /// The selection in the body or a comment, or null.
    string? SelectedReaderText() =>
        FocusManager?.GetFocusedElement() is SelectableTextBlock { SelectedText: { Length: > 0 } text } b
        && (b == EntryBody || b.Parent == CommentsList) ? text : null;

    string? SelectionToAsk()
    {
        if (_current != null && SelectedReaderText() is { } text) return text.Trim();
        Status.Text = "본문이나 댓글에서 물어볼 부분을 먼저 선택하세요.";
        return null;
    }

    void AskDefault()
    {
        if (SelectionToAsk() is not { } sel) return;
        if (Snippets.All is [var first, ..]) _ = Ask(Snippets.Question(first.Text, sel));
        else Status.Text = "rss/snippets.md에 스니펫이 없습니다. A로 직접 물어볼 수 있습니다.";
    }

    void AskPick()
    {
        if (SelectionToAsk() is not { } sel) return;
        OpenPalette("스니펫 검색 또는 질문 입력 — Enter 실행 · Esc 닫기", q =>
        [
            .. Snippets.All.Where(s => q == "" || s.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Select(s => new Command("", s.Name, () => _ = Ask(Snippets.Question(s.Text, sel)))),
            .. q == "" ? [] : new[] { new Command("", "직접 질문: " + q, () => _ = Ask(Snippets.Question(q, sel))) },
        ]);
    }

    async Task Ask(string question)
    {
        if (_current is not { } item) return;
        var list = _asks.TryGetValue(AskKey(item), out var l) ? l : _asks[AskKey(item)] = [];
        var input = ChatInput(item, Answered(list), question); // built now: _readerText follows the shown entry
        var qa = new Qa(question);
        list.Add(qa);
        ShowAiPanel(true);
        ShowAsks(item);
        try { qa.A = await Summarizer.Ask(input); }
        catch (Exception ex) { (qa.A, qa.Failed) = ("답하지 못했습니다: " + ex.Message, true); }
        if (_current == item) ShowAsks(item);
    }

    static List<Qa> Answered(List<Qa> list) => [.. list.Where(x => x.A != null && !x.Failed)];

    /// Same shape as native-host/clip_host.mjs chatInput (prompts/chat.md expects it). No question → for pasting.
    string ChatInput(EntryItem item, List<Qa> history, string? question) =>
        $"<document>\n# {item.Title}\n\n{item.Dto.Url}\n\n{_readerText}\n</document>\n"
        + $"<summary>\n{Summarizer.Cached(item.Dto.Id, Summarizer.Summary)}\n</summary>\n"
        + $"<history>\n{string.Join("\n", history.Select(x => $"<q>{x.Q}</q>\n<a>{x.A}</a>"))}\n</history>"
        + (question == null ? "" : $"\n<question>\n{question}\n</question>");

    /// Fills the panel's 질문 section for the entry shown (called on entry change too).
    void ShowAsks(EntryItem item)
    {
        var list = _asks.GetValueOrDefault(AskKey(item)) ?? [];
        AskText.Text = string.Join("\n\n— — —\n\n", list.Select(x => $"Q. {x.Q}\n\n{x.A ?? Summarizer.Label(Summarizer.Agent) + "가 답하는 중…"}"));
        AskSection.IsVisible = list.Count > 0;
        AskSpinner.IsVisible = list.Any(x => x.A == null);
    }

    async Task ContinueInChat()
    {
        if (_current is not { } item || Answered(_asks.GetValueOrDefault(AskKey(item)) ?? []) is not { Count: > 0 } done)
        {
            Status.Text = "이어갈 질문이 없습니다. a나 A로 먼저 물어보세요.";
            return;
        }
        await CopyText("아래 글(<document>)과 요약, 앞서 나눈 문답(<history>)을 바탕으로 이어서 질문할게요.\n\n"
            + ChatInput(item, done, null), "질문과 맥락");
        await OpenLink(new Uri("https://claude.ai/new"));
        Status.Text = "질문과 맥락을 복사했습니다. 열린 Claude 창에 붙여넣으세요.";
    }
}
