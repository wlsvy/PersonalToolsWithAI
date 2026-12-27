# Agent Chat Panel & QuickChat — design (AI)

요약: [chat.md](chat.md)

Requests E35 (search central overlay), E36 (Agent Chat separate right pane), E37 (QuickChat central overlay with Ask + Inline Edit + Snippets) (2026-12-19). Standalone inside `editor/` (no shared code with `rss/*` or `native-host/*`, per [plan.ai.md](plan.ai.md)).

## 1. Architecture & File Layout

```
editor/
  core/
    ChatSupport.cs              UI-free pure types & helpers:
                                - ChatRole, ChatContextKind, ChatContextItem, ChatTurn (incl. Agent & ModelBadge), ChatThread
                                - ChatModelSpec & ChatAgentCatalog (per-agent model/effort matrix, ClampEffort, ResolveInvocation, icons ✻/✦)
                                - ChatSnippet + ParseSnippets(text) + ExpandSnippet(template, selection)
                                - ChatPrompt.BuildAskInput(...) / BuildEditInput(...)
                                - ChatMarkdown.SplitBlocks(text) -> text & fenced-code segments
                                - ChatMarkdown.UnwrapEditOutput(raw, originalHadFence)
    VimEngine.cs                Fix visual-mode <leader>a / <leader>i collision with text-object prefix (_leader == null guard)
  core.tests/
    ChatSupportTests.cs         Unit tests for snippets, prompt XML assembly, block splitting, fence unwrapping
    VimEngineTests.cs           Unit test for visual-mode <Space>aa / <Space>ae leader sequences
  desktop/
    LocalAgent.cs               Cross-OS CLI discovery & async runner (CancellationToken, process tree kill):
                                - "claude" (default): claude -p --model sonnet --system-prompt <sys> --tools "WebSearch,WebFetch" --allowedTools "WebSearch,WebFetch" --no-session-persistence --setting-sources "" --strict-mcp-config
                                - "antigravity": agy --input-format stream-json --output-format stream-json --model gemini-4-neon-medium --sandbox --disable-slash-commands -p=
    ProbeWindow.Chat.cs         Separate right pane (Grid.Column 6), thread list/new/clear, context chips (+현재 파일, +선택 영역, +파일 고르기), message cards & code-block copy/insert/replace
    ProbeWindow.QuickChat.cs    Top-center overlay (QuickChatBox): Ask & Edit modes (Tab toggles), snippets.md auto-seed + fuzzy picker, single-Undo inline buffer edit, "Chat에서 이어가기"
    Sessions.cs                 Extend Session record with optional List<ChatThread>? Chats = null, string? CurrentChatId = null
    EditorBuffer.cs             Extend Settings with ChatVisible, ChatWidth, Agent, ClaudeModel/ClaudeEffort, AgyModel/AgyEffort
    ProbeWindow.Layout.cs       7-column layout: 0 Sidebar | 1 Splitter | 2 Editor | 3 RightSplitter | 4 RightPanel (Images/TOC/Log) | 5 ChatSplitter | 6 ChatPanel
    ProbeWindow.axaml(.cs)      SearchBar moved to top-center overlay (PlaceSearchBar removed); ChatPanel & QuickChatBox XAML
    ProbeWindow.Palette.cs      Leader maps (ac, as, aa, ae), global shortcuts (Cmd/Ctrl+K, Cmd/Ctrl+Shift+I), palette commands
    ProbeWindow.Chrome.cs       App menu items for Chat & QuickChat
    ProbeWindow.Help.cs         Shortcut guide section for Chat & QuickChat
```

## 2. Local Agent Runner (`desktop/LocalAgent.cs`)

- **Binary lookup** (`FindBinary(name)`):
  - Splits `PATH` by `Path.PathSeparator` plus standard user locations:
    - Windows (`OperatingSystem.IsWindows()`): `%LOCALAPPDATA%\Microsoft\WinGet\Links`, `%APPDATA%\npm`, `~/.local/bin`; probes `<name>.exe`, `<name>.cmd`, `<name>`. When resolved path ends with `.cmd` or `.bat`, launches via `cmd.exe` with `/d /s /c` using `ArgumentList` / safe quoting, `CreateNoWindow = true`.
    - macOS (`OperatingSystem.IsMacOS()`): `/opt/homebrew/bin`, `/usr/local/bin`, `~/.local/bin`; probes `<name>`.
- **Conversation-first isolation & Model/Effort resolution (`ChatAgentCatalog.ResolveInvocation`)**:
  - `WorkingDirectory = Path.GetTempPath()` so repo-level `CLAUDE.md`/hooks do not hijack writing prompts.
  - `claude` (`✻` `U+273B`): models `sonnet` (default), `opus` (`low..max`), `haiku` (`low..xhigh`). Passes `-p --model <cliModel> [--effort <cliEffort>] --system-prompt <systemPrompt> --tools "WebSearch,WebFetch" --allowedTools "WebSearch,WebFetch" --no-session-persistence --setting-sources "" --strict-mcp-config`, UTF-8 stdin without BOM. Inline Edit (`forEdit: true`) forces fast `sonnet` with `--tools ""` and omits `--effort`.
  - `antigravity` (`✦` `U+2726`): models `gemini-4-neon` (`low..xhigh`, default `gemini-4-neon-medium`), `gemini-4-carbon` (`low..high`), `gemini-helium` (`low..xhigh`), `gemini-4-hydrogen` (`low..xhigh`), `orchestrator-neon` (no effort), `claude-sonnet-5-5` / `claude-opus-5-5` (`low/medium/high/max`). Resolves `--model <base>-<effort>` (or default CLI model when effort is `null`) with `--input-format stream-json --output-format stream-json --sandbox --disable-slash-commands -p=`. Inline Edit forces `gemini-4-neon-medium`.
  - Unsupported effort values are clamped down via `ChatAgentCatalog.ClampEffort` (`low < medium < high < xhigh < max`), and `"default"` (`null`) omits `--effort`.
- **Cancellation**: `CancellationToken` registers `process.Kill(entireProcessTree: true)` so clicking `중단` or pressing `Esc` in QuickChat terminates the child CLI immediately.

## 3. Separate Agent Chat Panel (`desktop/ProbeWindow.Chat.cs`, E36)

- **Grid columns**: outer `ChatLayout` (`ColumnDefinitions="*,0,0"`) wraps `Layout` (`280,1,*,1,480`) in Col 0, `ChatDivider` + `ChatSplitter` (`ZIndex 3`, `ResizeDirection="Columns"`) in Col 1 (width `1` when `_chatVisible` else `0`), and `ChatPanel` in Col 2 (`MinWidth = 280` when shown else `0`, width `_chatWidth`, default `420`, saved in `Settings.ChatWidth` and `Settings.ChatVisible`). This ensures `ChatSplitter` always resizes against the flexible workspace (`*`) whether `Images`/`TOC`/`Log` is open or hidden.
- **Context selection ("선택해서 보내기")**:
  - Explicit `_chatContexts` list per active thread (or composer):
    - `+ 현재 파일`: attaches `_current` buffer by path/name (reads latest `Document.Text` at send time).
    - `+ 선택 영역`: snapshots current `Editor.SelectedText` with buffer name and `L<start>-L<end>` range (`Space as` from visual mode opens Chat, attaches the visual selection chip, exits visual mode, and focuses `ChatInput`).
    - `+ 파일`: opens fuzzy picker over open buffers + workspace files (`ListFiles(_cwd)`) to attach any file.
  - Chips render in a `WrapPanel` above `ChatInput` with click-to-remove `✕`.
- **Session persistence**:
  - `Session` (`desktop/Sessions.cs`): `Session(WorkingDirectory, Buffers, Current, Chats, CurrentChatId)`.
  - Backward-compatible with existing session JSONs (`Chats` null → creates one default `ChatThread`).
  - Saved automatically into `sessions/last.json` on turn completion / thread change / exit, and included in named sessions (`Space ss` / `Space sl`).
- **Response rendering, speech bubbles & actions**:
  - `ChatTurn.Agent` and `ChatTurn.ModelBadge` persist the normalized agent ID (`"claude"` / `"antigravity"`) and resolved model·effort badge per turn (nullable for backward compatibility with older session JSONs).
  - User questions render as right-aligned speech bubbles (`BuildSpeechBubble`, top-right vector tail, neutral `ChatUserBubbleBg`/`ChatUserBubbleBorder`) and assistant replies render as left-aligned speech bubbles (top-left vector tail) tinted per model in both Light and Dark `ThemeDictionaries`: `ChatAgyBubble*` (`✦` blue) for Antigravity, `ChatClaudeBubble*` (`✻` orange) for Claude, and `ChatErrorBubble*` on failure. `ChatAgentButton` toggles agents while `ChatModelButton` (`Space am` / `Cmd+M` in `ChatInput`) opens the fuzzy model·effort picker (`PickAgentModel`).
  - Assistant reply parsed via `ChatMarkdown.SplitBlocks(answer)` into prose blocks and fenced code blocks (`Border` with monospace `SelectableTextBlock` + header action bar: `복사`, `커서에 삽입`, `선택 교체`).
  - Each prose block renders inside a single `SelectableTextBlock` via `ChatMarkdown.ToInlineRuns(text)` (`PopulateMarkdownInlines`, reusing `MarkdownSyntax.Parse` for headings, bold, italic, inline code, links, list bullets, horizontal rules, and quotes) so multi-paragraph drag-selection never breaks; a per-turn `원문 보기`/`서식 보기` toggle switches the bubble to raw monospace text. QuickChat's `QuickAnswerText` uses the same `PopulateMarkdownInlines` and passes its executing agent ID into `ContinueQuickChatInPanel`.
  - Bubble footer (`WrapPanel`) has whole-reply `복사`, `커서에 삽입`, `선택 교체` (always using raw `turn.Answer`).
  - Buffer insertion/replacement runs inside `Document.UndoStack.StartUndoGroup()` / `EndUndoGroup()` so vim `u` reverts it in a single step.

## 4. QuickChat Central Overlay (`desktop/ProbeWindow.QuickChat.cs`, E37)

- **Overlay placement**: Top-center card (`Width="600"`, `Margin="0,48,0,0"`), matching `Palette` and `SearchBar`.
- **Captured target**: Opening QuickChat snapshots `(Buffer, CaretOffset, SelectionStart, SelectionLength, SelectedText, StartLine, EndLine)` before moving focus to `QuickChatInput`, then exits vim visual/insert mode cleanly if needed while keeping the snapshot range.
- **Two modes (`QuickMode.Ask` / `QuickMode.Edit`)**:
  - `Tab` (or clicking the mode pill) switches between `질문 (Ask)` and `편집 (Edit)`.
  - Entry shortcuts:
    - `Space aa`: QuickChat in **Ask** mode.
    - `Space ae` or `Cmd+K` (`Ctrl+K` on Windows): QuickChat in **Edit** mode when selection exists (or Edit-insert at caret; `Tab` switches to Ask anytime).
- **Snippets (repo `Config/snippets.md`, located via `[CallerFilePath]`; first run copies the old `ApplicationData/editor/snippets.md` or seeds defaults)**:
  - Auto-created with default Korean presets (`설명`, `요약`, `다듬기`, `교정`, `번역`, `목록 정리`) if missing; editable in-app via palette command `"AI 스니펫 파일 열기"`.
  - Format: `## [ask|edit] 이름` (optional `[ask]` or `[edit]` tag sets recommended mode; `{selection}` / `{clipboard}` placeholders; clipboard empty → red toast and no run; otherwise selection rides as target text).
  - Typing in `QuickChatInput` filters snippets fuzzily via `Fuzzy.Filter`; row 0 when text is non-empty can either run a matched snippet or `"직접 지시: <typed>"` (pressing `Enter` runs the selected row; `Shift+Enter` or selecting `"직접 지시"` forces raw prompt).
- **Execution**:
  - **Ask mode**: shows response inside `QuickChatAnswerPanel` with `[Chat에서 이어가기 (Enter)]`, `[복사]`, `[본문 반영]`, `[닫기 (Esc)]`. Handoff appends the turn + target context to a thread in `ChatPanel`, opens `ChatPanel`, closes QuickChat, and focuses `ChatInput`.
  - **Edit mode**: prompts agent to return only replacement/inserted text, unwraps accidental outer code fences via `ChatMarkdown.UnwrapEditOutput`, applies to target buffer in one `UndoStack` group, selects/moves caret to the edited text, closes QuickChat, focuses `Editor.TextArea`, and toasts `"편집 적용됨 (u로 실행 취소)"`.

## 5. Search Overlay Unification (E35)

- `SearchBar` in `ProbeWindow.axaml` becomes a top-center card (`Width="480"`, `Margin="0,48,0,0"`, `HorizontalAlignment="Center"`, `VerticalAlignment="Top"`, `PaletteBg` + `BoxShadow`).
- Delete `PlaceSearchBar()` in `ProbeWindow.axaml.cs`; `Editor.TextArea.GotFocus` closes `SearchBar` and `QuickChatBox` alongside `Palette`, `Help`, `SettingsBox`.

## 6. Cross-OS & Verification

- Paths via `Path.Combine` + `Environment.GetFolderPath(SpecialFolder.ApplicationData)` (`sessions/*.json`; `snippets.md` lives in the repo).
- CLI lookup handles macOS (`/opt/homebrew/bin`, `/usr/local/bin`, `~/.local/bin`) and Windows (`WinGet\Links`, `AppData\Roaming\npm`, `~/.local/bin`, `.exe`/`.cmd`).
- Keyboard shortcuts use `OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control` for `Cmd/Ctrl+K` and `Cmd/Ctrl+Shift+I`.
- Verify: `dotnet run --project editor/core.tests` and `dotnet build editor/desktop` (0 errors). State Windows runtime & `.cmd` CLI execution as unverified on macOS.
