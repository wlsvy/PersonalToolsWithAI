using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using EditorCore;

namespace EditorDesktop;

/// Separate far-right Agent Chat pane (E36, editor/docs/chat.md): coexists alongside Images / Contents / Log,
/// uses explicit opt-in context chips (+현재 파일, +선택 영역, +파일), persists conversation threads in Sessions,
/// and provides whole-reply and per-code-block Copy / Insert-at-caret / Replace-selection actions.
public partial class ProbeWindow
{
    static readonly FontFamily ChatMonoFont = new("Menlo, Consolas, monospace");
    static readonly double[] ChatHeadingSize = [17.5, 15.5, 14.5, 14.0, 13.5, 13.5];
    static readonly Geometry LeftTailFill = Geometry.Parse("M 9,0.5 L 1.2,0.5 C 0.3,0.5 0.1,1.3 0.7,1.9 L 7.5,10.5 L 9,10.5 Z");
    static readonly Geometry LeftTailStroke = Geometry.Parse("M 8.5,0.5 L 1.2,0.5 C 0.3,0.5 0.1,1.3 0.7,1.9 L 7.5,10.5");
    static readonly Geometry RightTailFill = Geometry.Parse("M 0,0.5 L 7.8,0.5 C 8.7,0.5 8.9,1.3 8.3,1.9 L 1.5,10.5 L 0,10.5 Z");
    static readonly Geometry RightTailStroke = Geometry.Parse("M 0.5,0.5 L 7.8,0.5 C 8.7,0.5 8.9,1.3 8.3,1.9 L 1.5,10.5");
    static readonly BoxShadows BubbleShadow = BoxShadows.Parse("0 1 3 0 #18000000");

    readonly List<ChatThread> _chats = [new()];
    readonly HashSet<ChatTurn> _rawChatTurns = [];
    ChatThread _activeChat = null!;
    CancellationTokenSource? _chatCts;

    /// Snapshot of the editor target (caret or selection) captured before an overlay or button moves focus.
    sealed record EditorTarget(
        EditorBuffer Buffer,
        string FileLabel,
        int CaretOffset,
        int SelectionStart,
        int SelectionLength,
        string SelectedText,
        int StartLine,
        int EndLine)
    {
        public bool HasSelection => SelectionLength > 0 && SelectedText.Length > 0;
        public string RangeLabel => HasSelection
            ? (StartLine == EndLine ? $"{FileLabel}:{StartLine}" : $"{FileLabel}:{StartLine}-{EndLine}")
            : $"{FileLabel}:{StartLine}";
    }

    void InitChat()
    {
        _activeChat = _chats[0];
        ChatAgentButton.Click += (_, _) => CycleAgent();
        ChatModelButton.Click += (_, _) => PickAgentModel();
        ChatNewButton.Click += (_, _) => NewChatThread(focusInput: true);
        ChatThreadsButton.Click += (_, _) => PickChatThread();
        ChatClearButton.Click += (_, _) => ClearCurrentChat();
        ChatAddCurrentButton.Click += (_, _) => AttachCurrentBufferToChat();
        ChatAddSelectionButton.Click += (_, _) => AttachSelectionToChat(focusChat: true);
        ChatAddFileButton.Click += (_, _) => PickContextFileForChat();
        ChatCancelButton.Click += (_, _) => CancelChatRun();

        ChatInput.AddHandler(KeyDownEvent, OnChatInputKey, RoutingStrategies.Tunnel);
        ActualThemeVariantChanged += (_, _) =>
        {
            if (ChatPanel.IsVisible) RenderChat();
            else RefreshAgentLabels();
        };
        RefreshAgentLabels();
    }

    (IBrush Bg, IBrush Border, IBrush Accent) GetAgentPalette(string? agentId, bool failed = false)
    {
        if (failed)
            return (ThemeBrush("ChatErrorBubbleBg"), ThemeBrush("ChatErrorBubbleBorder"), ThemeBrush("ChatErrorAccent"));
        return LocalAgent.Normalize(agentId) == LocalAgent.Antigravity
            ? (ThemeBrush("ChatAgyBubbleBg"), ThemeBrush("ChatAgyBubbleBorder"), ThemeBrush("ChatAgyAccent"))
            : (ThemeBrush("ChatClaudeBubbleBg"), ThemeBrush("ChatClaudeBubbleBorder"), ThemeBrush("ChatClaudeAccent"));
    }

    string CurrentModelBadge(string? agentId = null, bool forEdit = false)
    {
        var a = LocalAgent.Normalize(agentId ?? _settings.Agent);
        var (m, e) = _settings.GetModelPrefs(a);
        return ChatAgentCatalog.ResolveInvocation(a, m, e, forEdit).Badge;
    }

    void CycleAgent()
    {
        _settings.Agent = LocalAgent.Next(_settings.Agent);
        TrySave(_settings.Save, "설정 저장");
        RefreshAgentLabels();
        if (ChatPanel.IsVisible)
        {
            RenderChatHeader();
            if (_activeChat.Turns.Any(t => t.Agent == null))
                RenderChatMessages(scrollToEnd: false);
        }
        Toast($"AI 에이전트: {LocalAgent.Icon(_settings.Agent)} {LocalAgent.Label(_settings.Agent)} ({CurrentModelBadge()})");
    }

    void PickAgentModel()
    {
        var agentId = LocalAgent.Normalize(_settings.Agent);
        var (curModelId, curEffort) = _settings.GetModelPrefs(agentId);
        var curSpec = ChatAgentCatalog.ResolveModel(agentId, curModelId);
        var curClamped = ChatAgentCatalog.ClampEffort(curSpec, curEffort);
        var icon = LocalAgent.Icon(agentId);
        var agentLabel = LocalAgent.Label(agentId);

        var items = new List<PaletteCommand>();
        foreach (var m in ChatAgentCatalog.ModelsFor(agentId))
        {
            string?[] choices = [null, .. m.Efforts];
            foreach (var eff in choices)
            {
                var spec = m;
                var level = eff;
                var isActive = spec.Id == curSpec.Id && level == curClamped;
                var title = level == null ? $"{spec.Label} (기본)" : $"{spec.Label} · {level}";
                var desc = level == null ? spec.Description : $"{ChatAgentCatalog.EffortDescription(level)}  ·  {spec.Description}";
                items.Add(new PaletteCommand(
                    () => isActive ? $"● {icon} {title}   — {desc}" : $"  {icon} {title}   — {desc}",
                    () =>
                    {
                        _settings.SetModelPrefs(agentId, spec.Id, level);
                        TrySave(_settings.Save, "설정 저장");
                        RefreshAgentLabels();
                        Toast($"{icon} {agentLabel} 모델: {ChatAgentCatalog.FormatBadge(spec, level)}");
                    },
                    $"{agentLabel} {spec.Id} {level ?? "default"} {desc}"));
            }
        }

        var other = LocalAgent.Next(agentId);
        items.Add(new PaletteCommand(
            () => $"⇄ 에이전트 전환: {LocalAgent.Icon(other)} {LocalAgent.Label(other)} 모델 고르기…",
            () =>
            {
                _settings.Agent = other;
                TrySave(_settings.Save, "설정 저장");
                RefreshAgentLabels();
                if (ChatPanel.IsVisible) RenderChatHeader();
                PickAgentModel();
            },
            $"Switch agent {LocalAgent.Label(other)}"));

        ShowList($"{icon} {agentLabel} 모델 · Effort (현재: {CurrentModelBadge(agentId)})", items, "모델 또는 effort 검색 (예: opus high, carbon, xhigh)…");
    }

    void RefreshAgentLabels()
    {
        var (_, border, accent) = GetAgentPalette(_settings.Agent);
        ChatAgentButton.BorderBrush = border;
        ChatAgentButton.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock
                {
                    Text = LocalAgent.Icon(_settings.Agent),
                    Foreground = accent,
                    FontWeight = FontWeight.Bold,
                    VerticalAlignment = VerticalAlignment.Center,
                },
                new TextBlock
                {
                    Text = LocalAgent.Label(_settings.Agent),
                    VerticalAlignment = VerticalAlignment.Center,
                },
            },
        };
        ChatModelButton.BorderBrush = border;
        ChatModelButton.Content = CurrentModelBadge();
        if (QuickChatBox.IsVisible) UpdateQuickHeader();
    }

    List<ChatThread> CaptureChats() => _chats;

    void RestoreChats(List<ChatThread>? chats, string? currentId)
    {
        CancelChatRun();
        _chats.Clear();
        if (chats is { Count: > 0 }) _chats.AddRange(chats);
        else _chats.Add(new ChatThread());
        _activeChat = _chats.FirstOrDefault(c => c.Id == currentId) ?? _chats[0];
        if (ChatPanel.IsVisible) RenderChat();
    }

    EditorTarget? CaptureEditorTarget()
    {
        if (_current is not { } buffer) return null;
        var area = Editor.TextArea;
        var doc = Editor.Document;
        var fileLabel = buffer.Path is { } p ? Relative(p) : buffer.Name;
        if (!area.Selection.IsEmpty && area.Selection.SurroundingSegment is { Length: > 0 } seg)
        {
            var start = Math.Clamp(seg.Offset, 0, doc.TextLength);
            var len = Math.Clamp(seg.Length, 0, doc.TextLength - start);
            var text = doc.GetText(start, len);
            var l1 = doc.GetLineByOffset(start).LineNumber;
            var l2 = doc.GetLineByOffset(Math.Max(start, start + len - 1)).LineNumber;
            return new EditorTarget(buffer, fileLabel, area.Caret.Offset, start, len, text, l1, l2);
        }
        var caret = Math.Clamp(area.Caret.Offset, 0, doc.TextLength);
        var line = doc.GetLineByOffset(caret).LineNumber;
        return new EditorTarget(buffer, fileLabel, caret, caret, 0, "", line, line);
    }

    void OnChatInputKey(object? sender, KeyEventArgs e)
    {
        var cmd = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        var key = KeyNormalizer.ResolveKey(e);
        if (key == Key.Escape)
        {
            e.Handled = true;
            Editor.TextArea.Focus();
        }
        else if (e.Key is Key.Enter or Key.Return && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            SendChatMessage();
        }
        else if (key == Key.B && e.KeyModifiers == cmd)
        {
            e.Handled = true;
            AttachCurrentBufferToChat();
        }
        else if (key == Key.O && e.KeyModifiers == cmd)
        {
            e.Handled = true;
            PickContextFileForChat();
        }
        else if (key == Key.M && e.KeyModifiers == cmd)
        {
            e.Handled = true;
            PickAgentModel();
        }
    }

    // ---- threads

    void NewChatThread(bool focusInput)
    {
        CancelChatRun();
        var thread = new ChatThread();
        _chats.Insert(0, thread);
        _activeChat = thread;
        RenderChat();
        SaveSession();
        if (focusInput) FocusOrOpenChat();
    }

    void PickChatThread()
    {
        var items = _chats.Select(t => new PaletteCommand(
            () => t == _activeChat ? $"● {t.Title}" : t.Title,
            () =>
            {
                CancelChatRun();
                _activeChat = t;
                RenderChat();
                SaveSession();
                FocusOrOpenChat();
            },
            $"문답 {t.Turns.Count}개 · 컨텍스트 {t.Contexts.Count}개")).ToList();

        if (_chats.Count > 1)
        {
            items.Add(new PaletteCommand(
                () => $"현재 대화 삭제 ({_activeChat.Title})",
                () =>
                {
                    CancelChatRun();
                    _chats.Remove(_activeChat);
                    if (_chats.Count == 0) _chats.Add(new ChatThread());
                    _activeChat = _chats[0];
                    RenderChat();
                    SaveSession();
                    FocusOrOpenChat();
                },
                "Delete current chat thread"));
        }
        ShowList("대화 스레드 목록", items);
    }

    void ClearCurrentChat()
    {
        if (_activeChat.Turns.Count == 0 && _activeChat.Contexts.Count == 0) return;
        void Clear()
        {
            CancelChatRun();
            _activeChat.Turns.Clear();
            _activeChat.Contexts.Clear();
            _activeChat.Title = "새 대화";
            RenderChat();
            SaveSession();
            FocusOrOpenChat();
        }
        if (_activeChat.Turns.Count == 0) Clear();
        else ShowChoices($"현재 대화 \"{_activeChat.Title}\" 내용을 모두 비울까요?",
            [new(() => "취소", FocusOrOpenChat), new(() => "비우기", Clear)]);
    }

    // ---- opt-in context chips

    void AttachCurrentBufferToChat()
    {
        if (_current is not { } b) return;
        var label = b.Path is { } p ? Relative(p) : b.Name;
        if (_activeChat.Contexts.Any(c => c.Kind == ChatContextKind.File
            && ((b.Path != null && string.Equals(c.Path, b.Path, PathComparison)) || (b.Path == null && c.Label == label))))
        {
            Toast($"이미 첨부됨: {label}");
            return;
        }
        _activeChat.Contexts.Add(new ChatContextItem(ChatContextKind.File, label, b.Path, b.Path == null ? Editor.Document.Text : null));
        if (!_chatVisible) SetChatVisible(true);
        else RenderContextChips();
        SaveSession();
    }

    void AttachSelectionToChat(bool focusChat)
    {
        if (CaptureEditorTarget() is not { HasSelection: true } target)
        {
            Toast("편집기에서 먼저 영역을 선택해 주세요 (v / V)");
            return;
        }
        _vim.Handle(VimKey.Esc);
        _activeChat.Contexts.Add(new ChatContextItem(ChatContextKind.Selection, target.RangeLabel, target.Buffer.Path, target.SelectedText));
        if (!_chatVisible) SetChatVisible(true, focusInput: focusChat);
        else
        {
            RenderContextChips();
            if (focusChat) FocusOrOpenChat();
        }
        SaveSession();
        Toast($"선택 영역 첨부: {target.RangeLabel}");
    }

    async void PickContextFileForChat()
    {
        var root = _cwd;
        var openItems = _buffers.Select(b =>
        {
            var label = b.Path is { } p ? Relative(p) : b.Name;
            return new PaletteCommand(
                () => label,
                () =>
                {
                    if (!_activeChat.Contexts.Any(c => c.Kind == ChatContextKind.File && c.Label == label))
                    {
                        _activeChat.Contexts.Add(new ChatContextItem(ChatContextKind.File, label, b.Path, b.Path == null ? b.Document.Text : null));
                        if (!_chatVisible) SetChatVisible(true, focusInput: true);
                        else { RenderContextChips(); FocusOrOpenChat(); }
                        SaveSession();
                    }
                    else FocusOrOpenChat();
                },
                $"열린 버퍼 #{b.Id}");
        }).ToList();

        ShowList("채팅에 첨부할 파일 고르기", openItems, "열린 버퍼 또는 작업 폴더 파일 검색…");
        var (files, _) = await Task.Run(() => ListFiles(root));
        if (!Palette.IsVisible || root != _cwd) return;
        var openPaths = new HashSet<string>(_buffers.Where(b => b.Path != null).Select(b => b.Path!),
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var diskItems = files.Where(p => !openPaths.Contains(p)).Select(path =>
        {
            var rel = Path.GetRelativePath(root, path);
            return new PaletteCommand(
                () => rel,
                () =>
                {
                    if (!_activeChat.Contexts.Any(c => c.Kind == ChatContextKind.File && string.Equals(c.Path, path, PathComparison)))
                    {
                        _activeChat.Contexts.Add(new ChatContextItem(ChatContextKind.File, rel, path));
                        if (!_chatVisible) SetChatVisible(true, focusInput: true);
                        else { RenderContextChips(); FocusOrOpenChat(); }
                        SaveSession();
                    }
                    else FocusOrOpenChat();
                });
        });
        _items = [.. openItems, .. diskItems];
        FilterPalette();
    }

    List<(string Label, string Content)> ResolveContexts(IReadOnlyList<ChatContextItem> items)
    {
        var resolved = new List<(string, string)>();
        foreach (var item in items)
        {
            if (item.Kind == ChatContextKind.Selection)
            {
                if (!string.IsNullOrEmpty(item.SnapshotText))
                    resolved.Add(($"선택 영역 ({item.Label})", item.SnapshotText));
                continue;
            }
            if (item.Path is { } path)
            {
                if (_buffers.FirstOrDefault(b => b.Path != null && string.Equals(b.Path, path, PathComparison)) is { } open)
                {
                    var text = open == _current ? Editor.Document.Text : open.Document.Text;
                    resolved.Add((item.Label, text));
                    continue;
                }
                try
                {
                    if (File.Exists(path))
                    {
                        resolved.Add((item.Label, File.ReadAllText(path, Encoding.UTF8)));
                        continue;
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            if (!string.IsNullOrEmpty(item.SnapshotText))
                resolved.Add((item.Label, item.SnapshotText));
        }
        return resolved;
    }

    // ---- send / cancel / handoff from QuickChat

    void CancelChatRun()
    {
        if (_chatCts is not { } cts) return;
        _chatCts = null;
        try { cts.Cancel(); cts.Dispose(); }
        catch (ObjectDisposedException) { }
        ChatRunBar.IsVisible = false;
    }

    async void SendChatMessage()
    {
        var question = ChatInput.Text?.Trim() ?? "";
        if (question.Length == 0) return;
        if (_chatCts != null)
        {
            Toast("이전 응답이 끝날 때까지 기다리거나 중단을 눌러 주세요");
            return;
        }

        ChatInput.Text = "";
        var thread = _activeChat;
        if (thread.Turns.Count == 0) thread.Title = ChatPrompt.DeriveThreadTitle(question);

        var contexts = ResolveContexts(thread.Contexts);
        var history = thread.Turns
            .Where(t => !t.Failed && !string.IsNullOrEmpty(t.Answer))
            .Select(t => (t.Question, t.Answer!))
            .ToList();
        var promptInput = ChatPrompt.BuildAskInput(contexts, history, question);

        var agentId = LocalAgent.Normalize(_settings.Agent);
        var (modelId, effort) = _settings.GetModelPrefs(agentId);
        var (_, _, modelBadge) = ChatAgentCatalog.ResolveInvocation(agentId, modelId, effort);
        var turn = new ChatTurn
        {
            Question = question,
            Agent = agentId,
            ModelBadge = modelBadge,
            ContextLabels = thread.Contexts.Select(c => c.Kind == ChatContextKind.Selection ? $"✂ {c.Label}" : c.Label).ToList(),
        };
        thread.Turns.Add(turn);
        SaveSession();

        var cts = new CancellationTokenSource();
        _chatCts = cts;
        ChatRunStatus.Foreground = GetAgentPalette(agentId).Accent;
        ChatRunStatus.Text = $"{LocalAgent.Icon(agentId)} {LocalAgent.Label(agentId)} ({modelBadge}) 생각 중…";
        ChatRunBar.IsVisible = true;
        RenderChatMessages(scrollToEnd: true);

        try
        {
            turn.Answer = await LocalAgent.RunAsync(agentId, ChatPrompt.AskSystemPrompt, promptInput, cts.Token, modelId, effort);
        }
        catch (OperationCanceledException)
        {
            turn.Answer = "(중단됨)";
            turn.Failed = true;
        }
        catch (Exception ex)
        {
            turn.Answer = $"응답 실패: {ex.Message}";
            turn.Failed = true;
            Toast($"AI 응답 실패: {ex.Message}", error: true);
        }
        finally
        {
            if (_chatCts == cts)
            {
                _chatCts = null;
                cts.Dispose();
                ChatRunBar.IsVisible = false;
            }
        }

        SaveSession();
        if (ChatPanel.IsVisible && _activeChat == thread)
            RenderChatMessages(scrollToEnd: true);
    }

    /// Appends a completed QuickChat Q&A into the Chat panel so the user can keep conversing with full context.
    void ContinueQuickChatInPanel(ChatContextItem? context, string question, string answer, string? agentId = null, string? modelBadge = null)
    {
        var thread = _activeChat.Turns.Count == 0 && _activeChat.Contexts.Count == 0 ? _activeChat : new ChatThread();
        if (!ReferenceEquals(thread, _activeChat))
        {
            _chats.Insert(0, thread);
            _activeChat = thread;
        }
        if (thread.Turns.Count == 0) thread.Title = ChatPrompt.DeriveThreadTitle(question);
        var labels = new List<string>();
        if (context != null)
        {
            thread.Contexts.Add(context);
            labels.Add(context.Kind == ChatContextKind.Selection ? $"✂ {context.Label}" : context.Label);
        }
        var normAgent = LocalAgent.Normalize(agentId ?? _settings.Agent);
        thread.Turns.Add(new ChatTurn
        {
            Question = question,
            Answer = answer,
            Agent = normAgent,
            ModelBadge = modelBadge ?? CurrentModelBadge(normAgent),
            ContextLabels = labels,
        });
        SaveSession();
        SetChatVisible(true, focusInput: true);
    }

    // ---- rendering & buffer insertion/replacement actions

    void RenderChat()
    {
        RefreshAgentLabels();
        RenderChatHeader();
        RenderContextChips();
        RenderChatMessages(scrollToEnd: false);
    }

    void RenderChatHeader()
    {
        var muted = ThemeBrush("Muted");
        ChatTitle.Inlines = [new Run("Chat")];
        var detail = _chats.Count > 1 ? $"   {_activeChat.Title} ({_chats.IndexOf(_activeChat) + 1}/{_chats.Count})" : $"   {_activeChat.Title}";
        ChatTitle.Inlines.Add(new Run(detail) { Foreground = muted, FontSize = 12, FontWeight = FontWeight.Medium });
    }

    void RenderContextChips()
    {
        ChatContextChips.Children.Clear();
        var muted = ThemeBrush("Muted");
        var border = ThemeBrush("PaneBorder");
        var bg = ThemeBrush("MdCodeBg");
        if (_activeChat.Contexts.Count == 0)
        {
            ChatContextChips.Children.Add(new TextBlock
            {
                Text = "첨부된 컨텍스트 없음 (선택한 항목만 전송돼요)",
                FontSize = 11,
                Foreground = muted,
                Margin = new Thickness(2, 0, 0, 2),
            });
            return;
        }

        foreach (var item in _activeChat.Contexts.ToList())
        {
            var prefix = item.Kind == ChatContextKind.Selection ? "✂ " : "📄 ";
            var remove = new Button
            {
                Content = "✕",
                Padding = new Thickness(4, 0),
                MinHeight = 0,
                MinWidth = 0,
                FontSize = 10,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Focusable = false,
            };
            remove.Click += (_, _) =>
            {
                _activeChat.Contexts.Remove(item);
                RenderContextChips();
                SaveSession();
            };
            var chip = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2, 3, 2),
                Margin = new Thickness(0, 0, 5, 4),
                Background = bg,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = prefix + item.Label, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center },
                        remove,
                    },
                },
            };
            ChatContextChips.Children.Add(chip);
        }
    }

    void RenderChatMessages(bool scrollToEnd)
    {
        ChatMessages.Children.Clear();
        var muted = ThemeBrush("Muted");
        var userLabelBrush = ThemeBrush("MdHeading");
        var codeBg = ThemeBrush("MdCodeBg");
        var userBg = ThemeBrush("ChatUserBubbleBg");
        var userBorder = ThemeBrush("ChatUserBubbleBorder");

        if (_activeChat.Turns.Count == 0)
        {
            ChatMessages.Children.Add(new TextBlock
            {
                Text = "필요한 파일이나 선택 영역을 아래에서 골라 첨부하고 질문을 보내 보세요.\n(QuickChat: Cmd/Ctrl+K 또는 Space aa · Space ae)",
                Foreground = muted,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 8),
            });
            return;
        }

        foreach (var turn in _activeChat.Turns)
        {
            var turnGroup = new StackPanel { Spacing = 6 };

            // 1. User question speech bubble (right-aligned)
            var userHead = new DockPanel
            {
                Margin = new Thickness(4, 0, 10, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            var meLabel = new TextBlock
            {
                Text = "나",
                FontSize = 11.5,
                FontWeight = FontWeight.Bold,
                Foreground = userLabelBrush,
                VerticalAlignment = VerticalAlignment.Center,
            };
            DockPanel.SetDock(meLabel, Dock.Right);
            userHead.Children.Add(meLabel);
            if (turn.ContextLabels.Count > 0)
            {
                userHead.Children.Add(new TextBlock
                {
                    Text = string.Join(", ", turn.ContextLabels) + "  ·  ",
                    FontSize = 10.5,
                    Foreground = muted,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                });
            }
            var userBubble = BuildSpeechBubble(
                new SelectableTextBlock
                {
                    Text = turn.Question,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 13.5,
                    LineHeight = 20,
                },
                userBg,
                userBorder,
                alignRight: true);
            turnGroup.Children.Add(new StackPanel
            {
                Spacing = 3,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(32, 0, 0, 0),
                Children = { userHead, userBubble },
            });

            // 2. Assistant answer speech bubble (left-aligned, tinted per model: agy-blue / claude-orange)
            var agentId = LocalAgent.Normalize(turn.Agent ?? _settings.Agent);
            var agentLabel = LocalAgent.Label(agentId);
            var agentIcon = LocalAgent.Icon(agentId);
            var badgeSuffix = string.IsNullOrEmpty(turn.ModelBadge) ? "" : $" · {turn.ModelBadge}";
            var (aiBg, aiBorder, aiAccent) = GetAgentPalette(agentId, turn.Failed);

            var aiHead = new DockPanel { Margin = new Thickness(10, 0, 4, 0) };
            var isRaw = _rawChatTurns.Contains(turn);
            if (turn.Answer != null && !turn.Failed)
            {
                var currentTurn = turn;
                var rawToggle = SmallActionButton(isRaw ? "서식 보기" : "원문 보기", () =>
                {
                    if (!_rawChatTurns.Remove(currentTurn)) _rawChatTurns.Add(currentTurn);
                    RenderChatMessages(scrollToEnd: false);
                });
                rawToggle.Margin = new Thickness(8, 0, 0, 0);
                DockPanel.SetDock(rawToggle, Dock.Right);
                aiHead.Children.Add(rawToggle);
            }
            aiHead.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = agentIcon,
                        FontSize = 12,
                        FontWeight = FontWeight.Bold,
                        Foreground = aiAccent,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                    new TextBlock
                    {
                        Text = agentLabel + badgeSuffix,
                        FontSize = 11.5,
                        FontWeight = FontWeight.Bold,
                        Foreground = aiAccent,
                        VerticalAlignment = VerticalAlignment.Center,
                    },
                },
            });

            var aiStack = new StackPanel { Spacing = 7 };
            if (turn.Answer == null)
            {
                aiStack.Children.Add(new TextBlock
                {
                    Text = $"{agentLabel}가 답변을 작성하는 중…",
                    FontSize = 13,
                    Foreground = muted,
                });
            }
            else if (turn.Failed)
            {
                aiStack.Children.Add(new SelectableTextBlock
                {
                    Text = turn.Answer,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12.5,
                    Foreground = aiAccent,
                });
            }
            else if (isRaw)
            {
                aiStack.Children.Add(new SelectableTextBlock
                {
                    Text = turn.Answer,
                    FontFamily = ChatMonoFont,
                    FontSize = 12.5,
                    TextWrapping = TextWrapping.Wrap,
                });
                aiStack.Children.Add(BuildActionFooter(turn.Answer));
            }
            else
            {
                foreach (var block in ChatMarkdown.SplitBlocks(turn.Answer))
                {
                    if (!block.IsCode)
                    {
                        var prose = new SelectableTextBlock
                        {
                            TextWrapping = TextWrapping.Wrap,
                            FontSize = 13.5,
                            LineHeight = 20,
                        };
                        PopulateMarkdownInlines(prose, block.Text);
                        aiStack.Children.Add(prose);
                    }
                    else
                    {
                        var codeText = block.Text;
                        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
                        DockPanel.SetDock(actions, Dock.Right);
                        actions.Children.Add(SmallActionButton("복사", () => CopyToClipboard(codeText, "코드를 복사했어요")));
                        actions.Children.Add(SmallActionButton("커서 삽입", () => InsertIntoCurrentEditor(codeText, replaceSelection: false)));
                        actions.Children.Add(SmallActionButton("선택 교체", () => InsertIntoCurrentEditor(codeText, replaceSelection: true)));
                        bar.Children.Add(actions);
                        bar.Children.Add(new TextBlock
                        {
                            Text = block.Language.Length > 0 ? block.Language : "code",
                            FontSize = 11,
                            FontFamily = ChatMonoFont,
                            Foreground = muted,
                            VerticalAlignment = VerticalAlignment.Center,
                        });

                        aiStack.Children.Add(new Border
                        {
                            CornerRadius = new CornerRadius(7),
                            Padding = new Thickness(8, 6),
                            Background = codeBg,
                            BorderBrush = aiBorder,
                            BorderThickness = new Thickness(1),
                            Child = new StackPanel
                            {
                                Children =
                                {
                                    bar,
                                    new SelectableTextBlock
                                    {
                                        Text = codeText,
                                        FontFamily = ChatMonoFont,
                                        FontSize = 12.5,
                                        TextWrapping = TextWrapping.Wrap,
                                    },
                                },
                            },
                        });
                    }
                }
                aiStack.Children.Add(BuildActionFooter(turn.Answer));
            }

            var aiBubble = BuildSpeechBubble(aiStack, aiBg, aiBorder, alignRight: false);
            turnGroup.Children.Add(new StackPanel
            {
                Spacing = 3,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 20, 0),
                Children = { aiHead, aiBubble },
            });

            ChatMessages.Children.Add(turnGroup);
        }

        if (scrollToEnd)
            Dispatcher.UIThread.Post(() => ChatScroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    WrapPanel BuildActionFooter(string fullAnswer)
    {
        var footer = new WrapPanel { Margin = new Thickness(0, 2, 0, -2) };
        foreach (var (label, action) in new (string, Action)[]
        {
            ("전체 복사", () => CopyToClipboard(fullAnswer, "답변을 복사했어요")),
            ("커서에 삽입", () => InsertIntoCurrentEditor(fullAnswer, replaceSelection: false)),
            ("선택 교체", () => InsertIntoCurrentEditor(fullAnswer, replaceSelection: true)),
        })
        {
            var btn = SmallActionButton(label, action);
            btn.Margin = new Thickness(0, 0, 4, 4);
            footer.Children.Add(btn);
        }
        return footer;
    }

    static Grid BuildSpeechBubble(Control content, IBrush bg, IBrush border, bool alignRight)
    {
        var bubble = new Border
        {
            CornerRadius = alignRight ? new CornerRadius(13, 0, 13, 13) : new CornerRadius(0, 13, 13, 13),
            Padding = alignRight ? new Thickness(12, 8) : new Thickness(12, 9),
            Background = bg,
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            BoxShadow = BubbleShadow,
            Child = content,
        };

        // Tail overlaps the bubble's vertical border by 2px so its opaque fill cleanly hides the seam at any DPI scale.
        var tail = new Panel
        {
            Width = 9,
            Height = 12,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = alignRight ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            Margin = alignRight ? new Thickness(-2, 0, 0, 0) : new Thickness(0, 0, -2, 0),
            ZIndex = 1,
            IsHitTestVisible = false,
            Children =
            {
                new Avalonia.Controls.Shapes.Path
                {
                    Data = alignRight ? RightTailFill : LeftTailFill,
                    Fill = bg,
                },
                new Avalonia.Controls.Shapes.Path
                {
                    Data = alignRight ? RightTailStroke : LeftTailStroke,
                    Stroke = border,
                    StrokeThickness = 1,
                    StrokeLineCap = PenLineCap.Round,
                },
            },
        };

        var grid = new Grid
        {
            HorizontalAlignment = alignRight ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            ColumnDefinitions = alignRight
                ? new ColumnDefinitions("*,7")
                : new ColumnDefinitions("7,*"),
        };
        Grid.SetColumn(bubble, alignRight ? 0 : 1);
        Grid.SetColumn(tail, alignRight ? 1 : 0);
        grid.Children.Add(bubble);
        grid.Children.Add(tail);
        return grid;
    }

    /// Populates a single SelectableTextBlock with lightweight styled markdown Runs so drag-selection spans the whole block.
    void PopulateMarkdownInlines(SelectableTextBlock target, string markdown)
    {
        var accent = ThemeBrush("Heading");
        var mdHeading = ThemeBrush("MdHeading");
        var mdCode = ThemeBrush("MdCode");
        var mdCodeBg = ThemeBrush("MdCodeBg");
        var muted = ThemeBrush("Muted");

        target.Text = null;
        target.Inlines!.Clear();
        foreach (var part in ChatMarkdown.ToInlineRuns(markdown))
        {
            var run = new Run(part.Text);
            if (part.HeadingLevel > 0)
            {
                run.FontSize = ChatHeadingSize[Math.Clamp(part.HeadingLevel, 1, 6) - 1];
                run.FontWeight = FontWeight.Bold;
                run.Foreground = mdHeading;
            }
            if (part.Bold) run.FontWeight = FontWeight.Bold;
            if (part.Italic) run.FontStyle = FontStyle.Italic;
            if (part.Code)
            {
                run.FontFamily = ChatMonoFont;
                if (part.HeadingLevel == 0) run.FontSize = 12.5;
                run.Foreground = mdCode;
                run.Background = mdCodeBg;
            }
            else if (part.Link)
            {
                run.Foreground = accent;
                run.TextDecorations = TextDecorations.Underline;
            }
            else if (part.ListMarker)
            {
                run.Foreground = accent;
                run.FontWeight = FontWeight.Bold;
            }
            else if (part.Muted || part.Quote)
            {
                run.Foreground = muted;
                if (part.Quote) run.FontStyle = FontStyle.Italic;
            }
            target.Inlines.Add(run);
        }
    }

    static Button SmallActionButton(string label, Action onClick)
    {
        var btn = new Button
        {
            Content = label,
            Padding = new Thickness(6, 2),
            MinHeight = 0,
            FontSize = 11,
            Focusable = false,
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    async void CopyToClipboard(string text, string toast)
    {
        if (Clipboard is not { } cb) return;
        await cb.SetTextAsync(OperatingSystem.IsWindows() ? text.Replace("\n", "\r\n") : text);
        Toast(toast);
    }

    /// Applies generated text into the active buffer inside one Undo group so a single vim `u` reverts it cleanly.
    void InsertIntoCurrentEditor(string text, bool replaceSelection)
    {
        if (CaptureEditorTarget() is not { } target) return;
        if (replaceSelection && target.HasSelection)
            ApplyTextToBuffer(target.Buffer, target.SelectionStart, target.SelectionLength, text, "선택 영역을 교체했어요 (u로 실행 취소)");
        else
            ApplyTextToBuffer(target.Buffer, target.CaretOffset, 0, text, "커서 위치에 삽입했어요 (u로 실행 취소)");
    }

    void ApplyTextToBuffer(EditorBuffer buffer, int offset, int length, string text, string toast)
    {
        if (_current != buffer && _buffers.Contains(buffer)) SwitchTo(buffer);
        _vim.Handle(VimKey.Esc);

        var normalized = text.Replace("\r\n", "\n");
        var doc = Editor.Document;
        var safeOffset = Math.Clamp(offset, 0, doc.TextLength);
        var safeLength = Math.Clamp(length, 0, doc.TextLength - safeOffset);

        doc.UndoStack.StartUndoGroup();
        try
        {
            doc.Replace(safeOffset, safeLength, normalized);
        }
        finally
        {
            doc.UndoStack.EndUndoGroup();
        }

        Editor.TextArea.ClearSelection();
        Editor.CaretOffset = Math.Clamp(safeOffset + normalized.Length, 0, doc.TextLength);
        Editor.TextArea.Caret.BringCaretToView();
        Editor.TextArea.Focus();
        RefreshBuffers();
        Toast(toast);
    }
}
