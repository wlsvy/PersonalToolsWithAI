using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using EditorCore;

namespace EditorDesktop;

/// Command palette, pickers and app-wide shortcuts. One overlay serves as the command list, the fuzzy pickers
/// (files, buffers), the choice prompt (unsaved changes, delete) and the text prompt (new file name).
/// Ctrl+Shift+P (Cmd+Shift+P on macOS) opens commands; typing filters fuzzily (fzf-style, Korean or English names);
/// ↑/↓ or Ctrl+N/Ctrl+P pick, Enter runs, Esc closes.
public partial class ProbeWindow
{
    /// Title is a function so a toggle can say what it will do now. Hint (English name, buffer number) is searched too.
    sealed record PaletteCommand(Func<string> Title, Action Run, string Hint = "", Func<Control>? View = null);

    const int MaxShown = 200;
    List<PaletteCommand> _commands = [];
    List<PaletteCommand> _items = [];
    List<PaletteCommand> _shown = [];
    Action<string>? _submit; // set while the palette is a text prompt
    Func<string, List<PaletteCommand>>? _dynamicItems; // set for custom dynamic pickers (e.g. Unicode symbols)

    void InitPalette()
    {
        _commands =
        [
            new(() => "파일 찾기 (Space ff)", FindFiles, "Find files"),
            new(() => "버퍼 찾기 (Space fb)", FindBuffers, "Find buffers"),
            new(() => "작업 디렉터리 설정 (Space cd)", SetWorkingDirectory, "Set working directory root cd"),
            new(() => "날씨 배경 미리보기", PreviewWeatherScene, "Weather scene preview backdrop theme"),
            new(() => _sidebarFolded ? "버퍼 목록 펴기 (Space e)" : "버퍼 목록 접기 (Space e)", ToggleSidebar, "Toggle sidebar buffer list fold collapse expand"),
            new(() => "세션 저장 (Space ss)", SaveNamedSession, "Session save"),
            new(() => "세션 불러오기 (Space sl)", LoadSessionCommand, "Session load list restore"),
            new(() => "세션 지우기 (Space sd)", DeleteSessionCommand, "Session delete"),
            new(() => "파일 열기", OpenFiles, "Open file"),
            new(() => "새 파일", NewFile, "New file"),
            new(() => "파일 저장 (Ctrl+S)", () => SaveCurrent(), "Save file write"),
            new(() => "버퍼 새로고침 (:e!)", ReloadCurrent, "Reload buffer refresh revert discard changes edit e!"),
            new(() => "버퍼 닫기", CloseCurrent, "Close buffer"),
            new(() => "파일 지우기", DeleteCurrentFile, "Delete file"),
            new(() => "다음 버퍼 (Ctrl+Tab)", () => CycleBuffer(1), "Next buffer"),
            new(() => "이전 버퍼 (Ctrl+Shift+Tab)", () => CycleBuffer(-1), "Previous buffer"),
            new(() => "단축키 안내 (F1)", OpenHelp, "Help shortcuts keymaps"),
            new(() => "특수문자 삽입 (Space su)", ShowSymbols, "Unicode special character symbol insert picker u2026 ellipsis"),
            new(() => _sticky ? "스티키 스크롤 끄기" : "스티키 스크롤 켜기", ToggleSticky, "Toggle sticky scroll pinned headings header"),
            new(() => "글꼴 · 간격 설정", OpenSettings, "Settings font typography letter spacing line height size preferences"),
            new(() => TypingGlowConfig.Enabled ? "타이핑 효과 끄기" : "타이핑 효과 켜기", ToggleTypingGlow, "Typing glow ambient edge effect toggle"),
            new(() => $"타이핑 효과 색상 모드 ({TypingGlowColorLabel(TypingGlowConfig.ColorMode)})", PickTypingGlowColorMode, "Typing glow color mode analogous left right pastel"),
            new(() => Editor.ShowLineNumbers ? "줄 번호 끄기" : "줄 번호 켜기", ToggleLineNumbers, "Toggle line numbers number gutter"),
            new(() => Editor.WordWrap ? "줄바꿈 끄기 (Space vw)" : "줄바꿈 켜기 (Space vw)", ToggleWrap, "Toggle text wrap word wrap line wrapping"),
            new(() => _markdownOn ? "마크다운 꾸밈 끄기" : "마크다운 꾸밈 켜기", ToggleMarkdown, "Markdown render highlight toggle"),
            new(() => _rightPanel == RightImages ? "이미지 패널 닫기" : "이미지 패널 열기", () => ToggleRightPanel(RightImages), "Image panel pictures toggle"),
            new(() => _rightPanel == RightToc ? "목차 패널 닫기" : "목차 패널 열기", () => ToggleRightPanel(RightToc), "Table of contents outline headings toc panel toggle"),
            new(() => _rightPanel == RightLog ? "디버그 로그 창 닫기" : "디버그 로그 창 열기", () => ToggleRightPanel(RightLog), "Toggle debug log"),
            new(() => _chatVisible ? "AI 채팅 패널 닫기 (Space ac)" : "AI 채팅 패널 열기 (Space ac)", ToggleChatPanel, "Agent chat panel toggle ai claude antigravity"),
            new(() => "AI 채팅 입력창으로 포커스", FocusOrOpenChat, "Focus agent chat input"),
            new(() => $"QuickChat 열기 ({(OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl")}+K)", OpenQuickChatSmart, "QuickChat inline ask edit ai snippet"),
            new(() => "QuickChat 질문 모드 (Space aa)", () => OpenQuickChat(QuickChatMode.Ask), "QuickChat ask question"),
            new(() => "QuickChat 편집 모드 (Space ae)", () => OpenQuickChat(QuickChatMode.Edit), "QuickChat inline edit replace"),
            new(() => "선택 영역을 AI 채팅에 첨부 (Space as)", () => AttachSelectionToChat(focusChat: true), "Attach selection to agent chat context"),
            new(() => "현재 파일을 AI 채팅에 첨부", AttachCurrentBufferToChat, "Attach current buffer file to agent chat context"),
            new(() => "AI 채팅에 파일 골라 첨부", PickContextFileForChat, "Pick file context for agent chat"),
            new(() => "AI 채팅 새 대화", () => NewChatThread(focusInput: true), "New agent chat thread conversation"),
            new(() => "AI 채팅 스레드 목록", PickChatThread, "Switch agent chat thread list history"),
            new(() => $"AI 에이전트 전환 (현재: {LocalAgent.Icon(_settings.Agent)} {LocalAgent.Label(_settings.Agent)})", CycleAgent, "Switch AI agent Claude Antigravity"),
            new(() => $"AI 모델 · Effort 설정 (Space am · 현재: {CurrentModelBadge()})", PickAgentModel, "AI model effort level reasoning sonnet opus haiku neon carbon helium hydrogen"),
            new(() => "AI 스니펫 파일 열기 (snippets.md)", OpenSnippetsFile, "Edit AI QuickChat snippets presets"),
        ];
        // Tunnel on the window so these work whatever has focus, before AvaloniaEdit or the vim layer see them.
        AddHandler(KeyDownEvent, OnGlobalKey, RoutingStrategies.Tunnel);
        Palette.AddHandler(KeyDownEvent, OnPaletteKey, RoutingStrategies.Tunnel);
        PaletteInput.TextChanged += (_, _) => FilterPalette();
        // Clicking back into the editor dismisses overlays (list items may take focus, so not on LostFocus).
        Editor.TextArea.GotFocus += (_, _) =>
        {
            ClosePalette(focusEditor: false);
            CloseQuickChat(focusEditor: false);
            SearchBar.IsVisible = false;
            _vim.SearchPreview = null;
            Help.IsVisible = false;
            SettingsBox.IsVisible = false;
        };
        PaletteList.Tapped += (_, _) => RunSelected();
        // telescope-style leader maps (neovimConfig/lua/plugins/telescope.lua) + AI chat/QuickChat leader maps.
        _vim.HostLeaderSequences.UnionWith(["ff", "fb", "cd", "ss", "sl", "sd", "e", "vw", "ac", "as", "aa", "ae", "am", "su"]);
        _vim.LeaderCommand += seq =>
        {
            Action? run = seq switch
            {
                "ff" => FindFiles,
                "fb" => FindBuffers,
                "cd" => SetWorkingDirectory,
                "ss" => SaveNamedSession,
                "sl" => LoadSessionCommand,
                "sd" => DeleteSessionCommand,
                "e" => ToggleSidebar,
                "vw" => ToggleWrap,
                "ac" => ToggleChatPanel,
                "as" => () => AttachSelectionToChat(focusChat: true),
                "aa" => () => OpenQuickChat(QuickChatMode.Ask),
                "ae" => () => OpenQuickChat(QuickChatMode.Edit),
                "am" => PickAgentModel,
                "su" => ShowSymbols,
                _ => null,
            };
            run?.Invoke();
        };
    }

    bool _focusLeader;

    void OnGlobalKey(object? sender, KeyEventArgs e)
    {
        var command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        var m = e.KeyModifiers;
        bool Is(Key key, PhysicalKey physical) => e.Key == key || e.PhysicalKey == physical;
        // Focus is outside the text (not in a text box either): Space e jumps back to the editor. Inside the editor
        // Space e stays the sidebar fold, so this only reads keys the vim engine never sees.
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (m == KeyModifiers.None && focused is not (AvaloniaEdit.Editing.TextArea or TextBox))
        {
            var armed = _focusLeader;
            _focusLeader = !armed && e.Key == Key.Space;
            if (_focusLeader) { e.Handled = true; return; }
            if (armed && e.Key == Key.E) { Editor.TextArea.Focus(); e.Handled = true; return; }
        }
        else _focusLeader = false;
        if (m == (command | KeyModifiers.Shift) && Is(Key.P, PhysicalKey.P))
        {
            if (Palette.IsVisible) ClosePalette();
            else ShowList(null, _commands);
        }
        else if (m == (command | KeyModifiers.Shift) && Is(Key.U, PhysicalKey.U))
        {
            if (Palette.IsVisible && _dynamicItems != null) ClosePalette();
            else ShowSymbols();
        }
        else if (m == command && Is(Key.K, PhysicalKey.K))
        {
            if (QuickChatBox.IsVisible) CloseQuickChat();
            else OpenQuickChatSmart();
        }
        else if ((m == (command | KeyModifiers.Shift) && Is(Key.I, PhysicalKey.I))
                 || (m == command && Is(Key.D2, PhysicalKey.Digit2)))
        {
            if (ChatInput.IsFocused) ToggleChatPanel();
            else FocusOrOpenChat();
        }
        else if (m == KeyModifiers.None && e.Key == Key.F1) ToggleHelp();
        else if (m == command && Is(Key.S, PhysicalKey.S)) SaveCurrent();
        // Back to the text from the sidebar / palette / chat / help, wherever the focus is (Editor.GotFocus closes the overlays).
        else if (m == command && Is(Key.D1, PhysicalKey.Digit1)) Editor.TextArea.Focus(); // the TextArea itself, or the caret stays hidden
        // rss/desk: Ctrl+Tab moves between tabs on both OS; here the tabs are buffers.
        else if (e.Key == Key.Tab && m == KeyModifiers.Control) CycleBuffer(1);
        else if (e.Key == Key.Tab && m == (KeyModifiers.Control | KeyModifiers.Shift)) CycleBuffer(-1);
        else return;
        e.Handled = true;
    }

    void ShowList(string? title, List<PaletteCommand> items, string placeholder = "검색 (퍼지, 한글·영문)")
    {
        _submit = null;
        _dynamicItems = null;
        _items = items;
        OpenPalette(title, placeholder, "");
        PaletteList.IsVisible = true;
        FilterPalette();
    }

    /// The choice prompt; the first item is selected, so put the safe one first for destructive actions.
    void ShowChoices(string title, List<PaletteCommand> choices) => ShowList(title, choices, "고르세요 (↑/↓, Enter)");

    void ShowInput(string title, string initial, Action<string> submit)
    {
        _dynamicItems = null;
        _items = [];
        OpenPalette(title, "Enter로 확인, Esc로 취소", initial);
        _submit = submit;
        PaletteList.IsVisible = false;
        PaletteInput.CaretIndex = initial.Length;
    }

    void OpenPalette(string? title, string placeholder, string text)
    {
        CloseQuickChat(focusEditor: false);
        SearchBar.IsVisible = false;
        _vim.SearchPreview = null;
        Help.IsVisible = false;
        SettingsBox.IsVisible = false;
        PaletteTitle.Text = title;
        PaletteTitle.IsVisible = title != null;
        PaletteInput.PlaceholderText = placeholder;
        PaletteInput.Text = text;
        Palette.IsVisible = true;
        PaletteInput.Focus();
    }

    void ClosePalette(bool focusEditor = true)
    {
        if (!Palette.IsVisible) return;
        Palette.IsVisible = false;
        _submit = null;
        _dynamicItems = null;
        _items = _shown = [];
        PaletteList.ItemsSource = null;
        if (focusEditor) Editor.TextArea.Focus();
    }

    bool _filtering, _filterAgain;

    /// Filters off the UI thread so typing never waits on a big list (e.g. 50k files). A key typed meanwhile only marks
    /// the filter dirty; when the running one ends it runs once more with the latest text (no queue of old queries).
    async void FilterPalette()
    {
        if (_submit != null) return;
        if (_filtering)
        {
            _filterAgain = true;
            return;
        }
        _filtering = true;
        try
        {
            do
            {
                _filterAgain = false;
                var query = PaletteInput.Text?.Trim() ?? "";
                if (_dynamicItems is { } dynamic)
                {
                    var itemsDynamic = await Task.Run(() => dynamic(query));
                    if (!Palette.IsVisible || _submit != null || !ReferenceEquals(dynamic, _dynamicItems)) continue;
                    _shown = itemsDynamic;
                    PaletteList.ItemsSource = itemsDynamic.Select(c => c.View?.Invoke() ?? Render(c, [])).ToList();
                    PaletteList.SelectedIndex = _shown.Count > 0 ? 0 : -1;
                    continue;
                }
                var items = _items;
                // Titles are read here: some touch UI properties, which a worker thread may not.
                var searchable = items.Select(c => (Command: c, Text: SearchText(c))).ToList();
                var matches = await Task.Run(() => Fuzzy.Filter(query, searchable, x => x.Text, MaxShown));
                if (!Palette.IsVisible || _submit != null || !ReferenceEquals(items, _items)) continue; // closed or replaced meanwhile
                _shown = matches.Select(x => x.Item.Command).ToList();
                PaletteList.ItemsSource = matches.Select(x => Render(x.Item.Command, x.Match.Positions)).ToList();
                PaletteList.SelectedIndex = _shown.Count > 0 ? 0 : -1;
            } while (_filterAgain);
        }
        finally { _filtering = false; }
    }

    static string SearchText(PaletteCommand c) => c.Hint == "" ? c.Title() : $"{c.Title()} {c.Hint}";

    /// Title, then the hint in a muted color; matched characters bold in the heading color (like telescope).
    Control Render(PaletteCommand c, int[] positions)
    {
        var title = c.Title();
        var text = new TextBlock();
        var hit = new HashSet<int>(positions);
        var accent = this.TryFindResource("Heading", ActualThemeVariant, out var h) && h is IBrush hb ? hb : Brushes.DodgerBlue;
        var muted = this.TryFindResource("Muted", ActualThemeVariant, out var mu) && mu is IBrush mb ? mb : Brushes.Gray;
        void Append(string s, int offset, IBrush? baseBrush)
        {
            var i = 0;
            while (i < s.Length)
            {
                var on = hit.Contains(offset + i);
                var j = i;
                while (j < s.Length && hit.Contains(offset + j) == on) j++;
                var run = new Run(s[i..j]);
                if (on)
                {
                    run.FontWeight = FontWeight.Bold;
                    run.Foreground = accent;
                }
                else if (baseBrush != null) run.Foreground = baseBrush;
                text.Inlines!.Add(run);
                i = j;
            }
        }
        Append(title, 0, null);
        if (c.Hint != "")
        {
            text.Inlines!.Add(new Run("   ") { Foreground = muted });
            Append(c.Hint, title.Length + 1, muted);
        }
        return text;
    }

    void OnPaletteKey(object? sender, KeyEventArgs e)
    {
        var ctrl = e.KeyModifiers == KeyModifiers.Control;
        switch (e.Key)
        {
            case Key.Escape: ClosePalette(); break;
            case Key.Enter: RunSelected(); break;
            case Key.Down when _shown.Count > 0: Move(1); break;
            case Key.Up when _shown.Count > 0: Move(-1); break;
            case Key.N when ctrl && _shown.Count > 0: Move(1); break;
            case Key.P when ctrl && _shown.Count > 0: Move(-1); break;
            default: return;
        }
        e.Handled = true;
    }

    void Move(int step)
    {
        PaletteList.SelectedIndex = (PaletteList.SelectedIndex + step + _shown.Count) % _shown.Count;
        PaletteList.ScrollIntoView(PaletteList.SelectedIndex);
    }

    void RunSelected()
    {
        if (_submit is { } submit)
        {
            var text = PaletteInput.Text ?? "";
            ClosePalette();
            submit(text);
            return;
        }
        if (PaletteList.SelectedIndex is var i && (i < 0 || i >= _shown.Count)) return;
        var command = _shown[i];
        var title = command.Title();
        ClosePalette();
        command.Run();
        Add($"── palette: {title}");
    }

    // ---- pickers

    static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase) { "node_modules", "bin", "obj", "Library", "TestResults" };
    const int MaxFiles = 50_000;

    /// telescope find_files: every file under the working directory, fuzzy by relative path.
    /// ponytail: skips hidden entries (incl. .git) and common build folders instead of reading .gitignore.
    async void FindFiles()
    {
        var root = _cwd;
        OpenPalette($"파일 찾기 — {root}", "파일을 모으는 중…", "");
        PaletteList.IsVisible = true;
        _items = [];
        var (files, capped) = await Task.Run(() => ListFiles(root));
        if (!Palette.IsVisible || root != _cwd) return; // closed or moved on meanwhile
        var items = files.Select(path =>
        {
            var rel = Path.GetRelativePath(root, path);
            return new PaletteCommand(() => rel, () => OpenPath(path));
        }).ToList();
        PaletteInput.PlaceholderText = $"파일 {files.Count:N0}개{(capped ? $" (최대 {MaxFiles:N0}개까지만)" : "")} — 퍼지 검색";
        _items = items;
        FilterPalette();
    }

    static (List<string> Files, bool Capped) ListFiles(string root)
    {
        var files = new List<string>();
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
        var pending = new Stack<string>([root]);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir, "*", options))
                {
                    if (Path.GetFileName(file).StartsWith('.')) continue;
                    files.Add(file);
                    if (files.Count >= MaxFiles) return (files, true);
                }
                foreach (var sub in Directory.EnumerateDirectories(dir, "*", options))
                {
                    var name = Path.GetFileName(sub);
                    if (!name.StartsWith('.') && !SkippedDirectories.Contains(name)) pending.Push(sub);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return (files, false);
    }

    /// telescope buffers: open buffers, fuzzy by relative path; the buffer number is searchable too.
    void FindBuffers() => ShowList("버퍼 찾기", _buffers.Select(b => new PaletteCommand(
        () => b.Path is { } p ? Relative(p) : b.Name, () => SwitchTo(b), $"#{b.Id}{(b.IsModified ? " ●" : "")}")).ToList());

    /// E39 special-character / Unicode picker: searches Korean name, English name, code point (`u2026`, `U+2026`, `2026`), or character.
    void ShowSymbols()
    {
        _submit = null;
        _items = [];
        _dynamicItems = query => UnicodeCatalog.Search(query, MaxShown)
            .Select(entry => new PaletteCommand(
                () => $"{entry.DisplayChar} {entry.KoreanName}",
                () => InsertUnicode(entry),
                $"{entry.EnglishName} {entry.Code}",
                () => RenderSymbolRow(entry)))
            .ToList();
        OpenPalette("특수문자 · 유니코드 삽입", "영문명 · 한글명 · u2026 · U+2026 · 문자 검색", "");
        PaletteList.IsVisible = true;
        FilterPalette();
    }

    Control RenderSymbolRow(UnicodeEntry entry)
    {
        var accent = this.TryFindResource("Heading", ActualThemeVariant, out var h) && h is IBrush hb ? hb : Brushes.DodgerBlue;
        var muted = this.TryFindResource("Muted", ActualThemeVariant, out var mu) && mu is IBrush mb ? mb : Brushes.Gray;
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("48,*,Auto"),
            Margin = new Avalonia.Thickness(0, 1),
        };
        var glyph = new TextBlock
        {
            Text = entry.DisplayChar,
            FontSize = entry.DisplayChar.Length > 1 ? 12 : 18,
            FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        var names = new StackPanel
        {
            Spacing = 1,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = entry.KoreanName, FontWeight = FontWeight.SemiBold, FontSize = 13 },
                new TextBlock { Text = entry.EnglishName, Foreground = muted, FontSize = 11.5 },
            },
        };
        var code = new TextBlock
        {
            Text = entry.Code,
            FontFamily = new FontFamily("Menlo, Consolas, monospace"),
            FontSize = 12,
            Foreground = accent,
            Margin = new Avalonia.Thickness(12, 0, 2, 0),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        Grid.SetColumn(glyph, 0);
        Grid.SetColumn(names, 1);
        Grid.SetColumn(code, 2);
        grid.Children.Add(glyph);
        grid.Children.Add(names);
        grid.Children.Add(code);
        return grid;
    }

    void InsertUnicode(UnicodeEntry entry)
    {
        var area = Editor.TextArea;
        if (area.Document is not { } doc) return;
        var at = area.Selection.IsEmpty ? area.Caret.Offset : area.Selection.SurroundingSegment.Offset;
        var length = area.Selection.IsEmpty ? 0 : area.Selection.Length;
        doc.Replace(at, length, entry.Char);
        area.ClearSelection();
        area.Caret.Offset = at + entry.Char.Length;
        area.Caret.BringCaretToView();
        Toast($"{entry.DisplayChar} ({entry.Code}) 삽입했어요");
    }
}
