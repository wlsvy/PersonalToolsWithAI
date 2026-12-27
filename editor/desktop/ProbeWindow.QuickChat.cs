using System.Runtime.CompilerServices;
using System.Text;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using EditorCore;

namespace EditorDesktop;

/// QuickChat top-center overlay (E37, editor/docs/chat.md): unifies fast inline Q&A (Ask) and single-Undo text
/// replacement/insertion (Edit), backed by user-editable presets in the repo's Config/snippets.md.
public partial class ProbeWindow
{
    // Lives in the repo (Config/snippets.md, shared with nvim and mytools) so it syncs over git; found from this source file's path, baked in at build time.
    // ponytail: a build moved to another folder keeps pointing at the old checkout; resolve at runtime if that ever matters.
    static readonly string SnippetsFilePath = Path.GetFullPath(Path.Combine(SourceDir(), "..", "..", "Config", "snippets.md"));
    static readonly string LegacySnippetsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "editor", "snippets.md");
    static string SourceDir([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    /// First run in the repo: carries over the old per-user file so existing edits survive, else seeds the defaults.
    static void EnsureSnippetsFile()
    {
        if (File.Exists(SnippetsFilePath)) return;
        if (File.Exists(LegacySnippetsPath)) File.Copy(LegacySnippetsPath, SnippetsFilePath);
        else File.WriteAllText(SnippetsFilePath, ChatSnippets.DefaultMarkdown);
    }

    sealed record QuickChoice(string Title, string Badge, string Detail, Action Run);

    QuickChatMode _quickMode = QuickChatMode.Ask;
    EditorTarget? _quickTarget;
    List<QuickChoice> _quickChoices = [];
    CancellationTokenSource? _quickCts;
    string? _quickLastQuestion, _quickLastAnswer, _quickLastAgent, _quickLastModelBadge;
    DateTime _snippetsStamp;
    List<ChatSnippet> _cachedSnippets = [];

    void InitQuickChat()
    {
        QuickChatBox.AddHandler(KeyDownEvent, OnQuickChatKey, RoutingStrategies.Tunnel);
        QuickModeButton.Click += (_, _) => ToggleQuickMode();
        QuickChatInput.TextChanged += (_, _) =>
        {
            if (_quickCts == null && _quickLastAnswer != null && (QuickChatInput.Text?.Length ?? 0) > 0)
            {
                // Typing a fresh prompt dismisses the previous Ask answer card and brings back the snippet picker.
                _quickLastAnswer = null;
                QuickAnswerBox.IsVisible = false;
                QuickSnippetList.IsVisible = true;
            }
            RefreshQuickChoices();
        };
        QuickSnippetList.Tapped += (_, _) => RunSelectedQuickChoice();
        QuickStopButton.Click += (_, _) => CancelQuickRun();
        QuickContinueButton.Click += (_, _) => HandoffQuickAnswerToChat();
        QuickApplyButton.Click += (_, _) =>
        {
            if (_quickLastAnswer is not { } ans) return;
            var target = _quickTarget ?? CaptureEditorTarget();
            CloseQuickChat(focusEditor: false);
            if (target != null)
            {
                var clean = ChatMarkdown.UnwrapEditOutput(ans, target.SelectedText);
                ApplyTextToBuffer(target.Buffer, target.SelectionStart, target.SelectionLength, clean,
                    target.HasSelection ? "선택 영역을 교체했어요 (u로 실행 취소)" : "커서 위치에 삽입했어요 (u로 실행 취소)");
            }
        };
        QuickCopyButton.Click += (_, _) =>
        {
            if (_quickLastAnswer is { } ans) CopyToClipboard(ans, "답변을 복사했어요");
        };
    }

    /// Opens QuickChat with smart mode selection: Cmd/Ctrl+K defaults to Edit when text is selected, Ask otherwise.
    void OpenQuickChatSmart()
    {
        var hasSelection = Editor.TextArea.Selection is { IsEmpty: false };
        OpenQuickChat(hasSelection ? QuickChatMode.Edit : QuickChatMode.Ask);
    }

    void OpenQuickChat(QuickChatMode mode)
    {
        ClosePalette(focusEditor: false);
        SearchBar.IsVisible = false;
        _vim.SearchPreview = null;
        Help.IsVisible = false;
        SettingsBox.IsVisible = false;
        CancelQuickRun();

        _quickTarget = CaptureEditorTarget();
        LeaveInsert(commitPreedit: true);

        _quickMode = mode;
        _quickLastQuestion = _quickLastAnswer = _quickLastAgent = _quickLastModelBadge = null;
        QuickAnswerBox.IsVisible = false;
        QuickSnippetList.IsVisible = true;
        QuickChatInput.Text = "";
        UpdateQuickHeader();
        RefreshQuickChoices();
        QuickChatBox.IsVisible = true;
        QuickChatInput.Focus();
    }

    void CloseQuickChat(bool focusEditor = true)
    {
        if (!QuickChatBox.IsVisible) return;
        CancelQuickRun();
        QuickChatBox.IsVisible = false;
        _quickChoices = [];
        QuickSnippetList.ItemsSource = null;
        _quickLastQuestion = _quickLastAnswer = _quickLastAgent = _quickLastModelBadge = null;
        if (focusEditor) Editor.TextArea.Focus();
    }

    void ToggleQuickMode()
    {
        _quickMode = _quickMode == QuickChatMode.Ask ? QuickChatMode.Edit : QuickChatMode.Ask;
        UpdateQuickHeader();
        RefreshQuickChoices();
        QuickChatInput.Focus();
    }

    void UpdateQuickHeader()
    {
        var isEdit = _quickMode == QuickChatMode.Edit;
        QuickModeButton.Content = isEdit ? "편집 (Edit)" : "질문 (Ask)";
        QuickModeButton.Foreground = ThemeBrush(isEdit ? "Modified" : "Heading");
        var agentId = LocalAgent.Normalize(_settings.Agent);
        var badge = CurrentModelBadge(agentId, forEdit: isEdit);
        var targetDesc = _quickTarget switch
        {
            { HasSelection: true } t => $"선택: {t.RangeLabel}",
            { } t => $"커서: {t.RangeLabel}",
            _ => "문서 없음",
        };
        QuickTargetText.Text = $"{targetDesc}  ·  {LocalAgent.Icon(agentId)} {LocalAgent.Label(agentId)} ({badge})";
    }

    List<ChatSnippet> LoadQuickSnippets()
    {
        // Live edits win if snippets.md is currently open in a buffer.
        if (_buffers.FirstOrDefault(b => b.Path != null && string.Equals(b.Path, SnippetsFilePath, PathComparison)) is { } open)
        {
            var text = open == _current ? Editor.Document.Text : open.Document.Text;
            return ChatSnippets.Parse(text);
        }

        try
        {
            EnsureSnippetsFile();
            var stamp = File.GetLastWriteTimeUtc(SnippetsFilePath);
            if (stamp != _snippetsStamp || _cachedSnippets.Count == 0)
            {
                _snippetsStamp = stamp;
                _cachedSnippets = ChatSnippets.Parse(File.ReadAllText(SnippetsFilePath, Encoding.UTF8));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (_cachedSnippets.Count == 0) _cachedSnippets = ChatSnippets.Parse(ChatSnippets.DefaultMarkdown);
        }
        return _cachedSnippets;
    }

    void OpenSnippetsFile()
    {
        try
        {
            EnsureSnippetsFile();
            OpenPath(SnippetsFilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Toast($"스니펫 파일을 열지 못했어요: {e.Message}", error: true);
        }
    }

    void RefreshQuickChoices()
    {
        var query = QuickChatInput.Text?.Trim() ?? "";
        var snippets = LoadQuickSnippets();
        var choices = new List<QuickChoice>();

        ChatSnippet[] ordered =
        [
            .. snippets.Where(s => s.Mode == _quickMode),
            .. snippets.Where(s => s.Mode == null),
            .. snippets.Where(s => s.Mode != null && s.Mode != _quickMode),
        ];

        string BadgeOf(QuickChatMode? m) => (m ?? _quickMode) == QuickChatMode.Edit ? "편집" : "질문";
        QuickChoice ToChoice(ChatSnippet s) => new(
            s.Name,
            BadgeOf(s.Mode),
            s.Prompt.Replace('\n', ' '),
            () => ExecuteQuickChat(s.Prompt, s.Mode ?? _quickMode, s.Name));

        if (query.Length == 0)
        {
            choices.AddRange(ordered.Select(ToChoice));
        }
        else
        {
            var nameHits = Fuzzy.Filter(query, ordered, s => s.Name, 20).Select(h => h.Item).ToList();
            choices.AddRange(nameHits.Select(ToChoice));

            var modeLabel = _quickMode == QuickChatMode.Edit ? "편집" : "질문";
            choices.Add(new QuickChoice(
                $"직접 {modeLabel}: {query}",
                modeLabel,
                _quickMode == QuickChatMode.Edit ? "입력한 지시로 본문 수정·삽입" : "입력한 질문으로 바로 묻기",
                () => ExecuteQuickChat(query, _quickMode, null)));

            var nameSet = new HashSet<ChatSnippet>(nameHits);
            var bodyHits = Fuzzy.Filter(query, ordered.Where(s => !nameSet.Contains(s)), s => s.Prompt, 10).Select(h => h.Item);
            choices.AddRange(bodyHits.Select(ToChoice));
        }

        _quickChoices = choices;
        QuickSnippetList.ItemsSource = choices.Select(RenderQuickChoice).ToList();
        QuickSnippetList.SelectedIndex = choices.Count > 0 ? 0 : -1;
    }

    Control RenderQuickChoice(QuickChoice c)
    {
        var accent = ThemeBrush(c.Badge == "편집" ? "Modified" : "Heading");
        var muted = ThemeBrush("Muted");
        var tb = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        tb.Inlines!.Add(new Run($"[{c.Badge}] ") { Foreground = accent, FontWeight = FontWeight.Bold, FontSize = 11.5 });
        tb.Inlines.Add(new Run(c.Title) { FontWeight = FontWeight.SemiBold });
        if (!string.IsNullOrEmpty(c.Detail))
            tb.Inlines.Add(new Run("   " + c.Detail) { Foreground = muted, FontSize = 12 });
        return tb;
    }

    void OnQuickChatKey(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers == KeyModifiers.Control;
        var key = KeyNormalizer.ResolveKey(e);
        if (key == Key.Escape)
        {
            e.Handled = true;
            if (_quickCts != null) CancelQuickRun();
            else CloseQuickChat();
            return;
        }
        if (key == Key.Tab)
        {
            e.Handled = true;
            ToggleQuickMode();
            return;
        }
        if (e.Key is Key.Enter or Key.Return)
        {
            e.Handled = true;
            if (_quickCts != null) return;
            if (_quickLastAnswer != null && string.IsNullOrWhiteSpace(QuickChatInput.Text))
            {
                HandoffQuickAnswerToChat();
                return;
            }
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && (QuickChatInput.Text?.Trim() ?? "") is { Length: > 0 } raw)
            {
                ExecuteQuickChat(raw, _quickMode, null);
                return;
            }
            RunSelectedQuickChoice();
            return;
        }
        if (QuickSnippetList.IsVisible && _quickChoices.Count > 0)
        {
            if (e.Key == Key.Down || (ctrl && key == Key.N)) { MoveQuickSelection(1); e.Handled = true; }
            else if (e.Key == Key.Up || (ctrl && key == Key.P)) { MoveQuickSelection(-1); e.Handled = true; }
        }
    }

    void MoveQuickSelection(int step)
    {
        QuickSnippetList.SelectedIndex = (QuickSnippetList.SelectedIndex + step + _quickChoices.Count) % _quickChoices.Count;
        QuickSnippetList.ScrollIntoView(QuickSnippetList.SelectedIndex);
    }

    void RunSelectedQuickChoice()
    {
        var i = QuickSnippetList.SelectedIndex;
        if (i >= 0 && i < _quickChoices.Count) _quickChoices[i].Run();
    }

    void CancelQuickRun()
    {
        if (_quickCts is not { } cts) return;
        _quickCts = null;
        try { cts.Cancel(); cts.Dispose(); }
        catch (ObjectDisposedException) { }
        QuickStopButton.IsVisible = false;
        if (QuickAnswerBox.IsVisible && _quickLastAnswer == null)
        {
            QuickAnswerBox.IsVisible = false;
            QuickSnippetList.IsVisible = true;
        }
    }

    async void ExecuteQuickChat(string promptTemplate, QuickChatMode mode, string? snippetName)
    {
        CancelQuickRun();
        _quickMode = mode;
        UpdateQuickHeader();

        var target = _quickTarget ?? CaptureEditorTarget();
        var selection = target?.HasSelection == true ? target.SelectedText : null;
        string? clipboard = null;
        if (promptTemplate.Contains(ChatSnippets.ClipboardToken, StringComparison.Ordinal))
        {
            clipboard = Clipboard is { } cb ? await cb.TryGetTextAsync() : null;
            if (string.IsNullOrEmpty(clipboard))
            {
                Toast("클립보드에 텍스트가 없어요", error: true);
                return;
            }
        }
        var (instruction, inlined) = ChatSnippets.Expand(promptTemplate, selection, clipboard);
        var displayQuestion = snippetName != null && selection != null && !inlined
            ? $"[{snippetName}] {instruction}"
            : instruction;

        var agentId = LocalAgent.Normalize(_settings.Agent);
        var isEdit = mode == QuickChatMode.Edit;
        var (modelId, effort) = _settings.GetModelPrefs(agentId);
        var (_, _, modelBadge) = ChatAgentCatalog.ResolveInvocation(agentId, modelId, effort, forEdit: isEdit);
        var cts = new CancellationTokenSource();
        _quickCts = cts;
        _quickLastQuestion = displayQuestion;
        _quickLastAnswer = null;
        _quickLastAgent = agentId;
        _quickLastModelBadge = modelBadge;

        QuickSnippetList.IsVisible = false;
        QuickAnswerBox.IsVisible = true;
        QuickStopButton.IsVisible = true;
        QuickContinueButton.IsVisible = QuickApplyButton.IsVisible = QuickCopyButton.IsVisible = false;
        QuickAnswerText.Inlines!.Clear();
        QuickAnswerText.Foreground = ThemeBrush("Muted");
        QuickAnswerText.Text = $"{LocalAgent.Icon(agentId)} {LocalAgent.Label(agentId)} ({modelBadge}) {(isEdit ? "편집 내용 생성 중…" : "답변 생성 중…")}";

        try
        {
            string sysPrompt, inputPayload;
            if (mode == QuickChatMode.Edit)
            {
                sysPrompt = ChatPrompt.EditSystemPrompt;
                inputPayload = ChatPrompt.BuildEditInput(
                    target?.RangeLabel ?? "[No Name]",
                    target?.SelectedText ?? "",
                    ExtractSurroundingLines(target, radius: 15),
                    instruction);
            }
            else
            {
                sysPrompt = ChatPrompt.AskSystemPrompt;
                var contexts = new List<(string Label, string Content)>();
                if (target?.HasSelection == true && !inlined)
                    contexts.Add(($"선택 영역 ({target.RangeLabel})", target.SelectedText));
                if (ExtractSurroundingLines(target, radius: 35) is { Length: > 0 } around)
                    contexts.Add(($"주변 문서 맥락 ({target?.FileLabel ?? "현재 버퍼"})", around));
                inputPayload = ChatPrompt.BuildAskInput(contexts, [], instruction);
            }

            var reply = await LocalAgent.RunAsync(agentId, sysPrompt, inputPayload, cts.Token, modelId, effort, forEdit: isEdit);
            if (_quickCts != cts) return;

            if (mode == QuickChatMode.Edit && target != null)
            {
                var edited = ChatMarkdown.UnwrapEditOutput(reply, target.SelectedText);
                CloseQuickChat(focusEditor: false);
                ApplyTextToBuffer(target.Buffer, target.SelectionStart, target.SelectionLength, edited,
                    target.HasSelection ? "편집 적용됨 (u로 실행 취소)" : "텍스트 삽입됨 (u로 실행 취소)");
                return;
            }

            _quickLastAnswer = reply;
            QuickChatInput.Text = "";
            QuickAnswerText.Foreground = null;
            PopulateMarkdownInlines(QuickAnswerText, reply);
            QuickContinueButton.IsVisible = QuickApplyButton.IsVisible = QuickCopyButton.IsVisible = true;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            QuickAnswerText.Inlines!.Clear();
            QuickAnswerText.Foreground = Brushes.IndianRed;
            QuickAnswerText.Text = $"실패: {ex.Message}";
        }
        finally
        {
            if (_quickCts == cts)
            {
                _quickCts = null;
                cts.Dispose();
                QuickStopButton.IsVisible = false;
            }
        }
    }

    string ExtractSurroundingLines(EditorTarget? target, int radius)
    {
        if (target == null) return "";
        var doc = target.Buffer == _current ? Editor.Document : target.Buffer.Document;
        if (doc.LineCount == 0 || doc.TextLength == 0) return "";
        if (doc.LineCount <= radius * 2 + 10) return doc.Text;

        var from = Math.Max(1, target.StartLine - radius);
        var to = Math.Min(doc.LineCount, target.EndLine + radius);
        var startOffset = doc.GetLineByNumber(from).Offset;
        var endOffset = doc.GetLineByNumber(to).EndOffset;
        return doc.GetText(startOffset, Math.Max(0, endOffset - startOffset));
    }

    void HandoffQuickAnswerToChat()
    {
        if (_quickLastQuestion is not { } q || _quickLastAnswer is not { } a) return;
        ChatContextItem? ctx = _quickTarget switch
        {
            { HasSelection: true } t => new ChatContextItem(ChatContextKind.Selection, t.RangeLabel, t.Buffer.Path, t.SelectedText),
            { } t => new ChatContextItem(ChatContextKind.File, t.FileLabel, t.Buffer.Path, t.Buffer.Path == null ? t.Buffer.Document.Text : null),
            _ => null,
        };
        var agentId = _quickLastAgent;
        var modelBadge = _quickLastModelBadge;
        CloseQuickChat(focusEditor: false);
        ContinueQuickChatInPanel(ctx, q, a, agentId, modelBadge);
    }
}
