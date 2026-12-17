using Avalonia;
using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using AvaloniaEdit.Rendering;
using EditorCore;

namespace EditorDesktop;

/// The editor window: AvaloniaEdit driven by the core VimEngine, plus a log of every key/text event so IME
/// behaviour can still be judged per OS and per Strategy (editor/docs/ime.md).
public partial class ProbeWindow : Window
{
    const int MaxLog = 300;
    readonly ObservableCollection<string> _log = [];
    readonly VimEngine _vim;
    readonly PreeditInputMethodClient _ime;
    VimMode _mode;
    bool _korean; // last IME state reported by ImeIndicator
    bool _swallowIme; // from the key that entered insert mode until its release
    Strategy _strategy = Strategy.PhysicalImeReset;

    public ProbeWindow()
    {
        InitializeComponent();
        Log.ItemsSource = _log;
        var area = Editor.TextArea;
        area.Background = Brushes.Transparent; // let EditorSurfaceBackdrop show behind the text (E29)
        // Low-saturation light blue that reads on both themes; text keeps its own color.
        area.SelectionBrush = new SolidColorBrush(Color.FromArgb(0x48, 0x7C, 0x9E, 0xC9));
        area.SelectionForeground = null;
        area.SelectionBorder = null;
        _vim = new VimEngine(new AvaloniaEditBuffer(area));
        _vim.Changed += OnVimChanged;
        area.TextView.BackgroundRenderers.Add(new HopRenderer(_vim));
        InitSearch();
        InitClipboard();
        area.TextView.BackgroundRenderers.Add(new SearchHighlight(_vim, () => ThemeBrush("MdCodeBg")));
        // Tunnel + handledEventsToo: see each event before AvaloniaEdit does, even ones something already handled.
        area.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        area.AddHandler(KeyUpEvent, (_, e) =>
        {
            Add($"KeyUp     key={e.Key} phys={e.PhysicalKey}");
            _swallowIme = false; // the key that entered insert mode is released: its jamo is over
            ApplyMode();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        area.AddHandler(TextInputEvent, OnTextInput, RoutingStrategies.Tunnel, handledEventsToo: true);
        _ime = new PreeditInputMethodClient(area);
        _ime.PreeditChanged += text => Add($"Preedit   \"{Show(text)}\"");
        _ime.CompositionDiscarded += text => Add($"Preedit   \"{Show(text)}\" reset (normal mode)");
        new ImeIndicator(area).Changed += korean =>
        {
            _korean = korean;
            Add($"ImeState  {(korean ? "한" : "A")}");
        };
        InitPalette();
        InitChrome();
        InitHelp();
        InitMarkdown();
        InitImages();
        InitOutline();
        InitBuffers();
        InitLayout();
        InitDashboard();
        InitTypography();
        Closing += OnClosing;
        Opened += (_, _) =>
        {
            ApplyMode();
            Editor.TextArea.Focus();
        };
    }

    /// "+y / <Space>y and "+p / <Space>p: the engine asks, the host talks to the OS clipboard (async).
    void InitClipboard()
    {
        _vim.ClipboardWrite += async text =>
        {
            if (Clipboard is not { } cb) return;
            await cb.SetTextAsync(OperatingSystem.IsWindows() ? text.Replace("\n", "\r\n") : text);
            Toast("클립보드에 복사했어요");
        };
        _vim.PasteRequested += async after =>
        {
            if (Clipboard is { } cb && await cb.TryGetTextAsync() is { Length: > 0 } text) _vim.PasteText(text, after);
        };
    }

    bool _searchForward;

    void InitSearch()
    {
        _vim.SearchRequested += forward =>
        {
            _searchForward = forward;
            SearchLabel.Text = forward ? "↓" : "↑";
            SearchBox.Text = "";
            PlaceSearchBar();
            SearchBar.IsVisible = true;
            SearchBox.Focus();
        };
        SearchBox.TextChanged += (_, _) =>
        {
            _vim.SearchPreview = SearchBox.Text;
            Editor.TextArea.TextView.InvalidateLayer(AvaloniaEdit.Rendering.KnownLayer.Selection);
        };
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            e.Handled = true;
            var text = SearchBox.Text ?? "";
            SearchBar.IsVisible = false;
            _vim.SearchPreview = null;
            // Focus after the box has finished handling this key, or it keeps the focus and the editor looks dead.
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                Editor.TextArea.Focus();
                if (e.Key == Key.Enter) _vim.Search(text, _searchForward);
                else _vim.CancelSearch();
            }, Avalonia.Threading.DispatcherPriority.Input);
        };
    }

    /// Puts the search popup just under the caret (clamped inside the window).
    void PlaceSearchBar()
    {
        var area = Editor.TextArea;
        var rect = area.Caret.CalculateCaretRectangle();
        var host = (Visual)SearchBar.Parent!;
        var p = area.TextView.TranslatePoint(new Point(rect.X - area.TextView.ScrollOffset.X, rect.Bottom - area.TextView.ScrollOffset.Y + 4), host) ?? new Point(40, 40);
        var max = host.Bounds;
        SearchBar.Margin = new Thickness(Math.Clamp(p.X, 8, Math.Max(8, max.Width - 270)), Math.Clamp(p.Y, 8, Math.Max(8, max.Height - 40)), 0, 0);
    }

    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        Add($"KeyDown   key={e.Key} phys={e.PhysicalKey} sym={Show(e.KeySymbol)} text={Show(e.KeyText)} alt={Show(e.AlternateKeyText)} "
            + $"mods={e.KeyModifiers}{(e.Handled ? " (already handled)" : "")}");
        if (Dashboard.IsVisible && OnDashboardKey(e)) return;
        if (e.Key == Key.F2)
        {
            CycleStrategy();
            e.Handled = true;
            return;
        }
        if (_vim.Mode == VimMode.Insert && e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            // AvaloniaEdit picks "\r\n" on Windows when the document has no line break yet; the engine expects "\n".
            InsertLineBreak();
            e.Handled = true;
            return;
        }
        var vim = KeyNormalizer.ToVim(e, _strategy);
        // r f F t T in Korean input mode: the key means its jamo (a single key cannot compose a syllable).
        if (vim != null && _korean && _vim.Pending is [.., 'r' or 'f' or 'F' or 't' or 'T'] && KeyNormalizer.Jamo(vim) is { } jamo) vim = jamo;
        if (vim != null) Add($"  → {vim}");
        if (vim == VimKey.Esc && _vim.Mode == VimMode.Insert) _ime.CommitPreedit(); // before the engine steps the caret back
        var wasInsert = _vim.Mode == VimMode.Insert;
        if (vim != null && _vim.Handle(vim))
        {
            // a / i / o ... with the Korean IME on: the IME also starts composing that key (ㅁ, ㅑ ...) right after we
            // enter insert mode. Keep discarding until the key is released.
            if (!wasInsert && _vim.Mode == VimMode.Insert)
            {
                _swallowIme = true;
                ApplyMode();
            }
            e.Handled = true;
            return;
        }
        // Outside insert mode nothing edits the text: let only navigation keys and Cmd/Win shortcuts through.
        if (_vim.Mode != VimMode.Insert && !e.KeyModifiers.HasFlag(KeyModifiers.Meta) && !IsNavigation(e.Key)) e.Handled = true;
    }

    void OnTextInput(object? sender, TextInputEventArgs e)
    {
        Add($"TextInput \"{Show(e.Text)}\"{(e.Handled ? " (already handled)" : "")}");
        if (_vim.Mode == VimMode.Insert && !_swallowIme) return;
        e.Handled = true;
        Add("  blocked (not insert mode)");
    }

    static bool IsNavigation(Key key) => key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown;

    void InsertLineBreak()
    {
        var area = Editor.TextArea;
        var at = area.Selection.IsEmpty ? area.Caret.Offset : area.Selection.SurroundingSegment.Offset;
        area.Document.Replace(at, area.Selection.IsEmpty ? 0 : area.Selection.Length, "\n");
        area.ClearSelection();
        area.Caret.Offset = at + 1;
        area.Caret.BringCaretToView();
    }

    void OnVimChanged()
    {
        if (_vim.Mode != _mode) ApplyMode();
        else UpdateStatus();
        Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Caret); // hop labels
    }

    void ApplyMode()
    {
        _mode = _vim.Mode;
        var insert = _mode == VimMode.Insert;
        Editor.TextArea.OverstrikeMode = !insert; // block caret outside insert mode
        if (_strategy == Strategy.PhysicalImeOff) InputMethod.SetIsInputMethodEnabled(Editor.TextArea, insert);
        _ime.DiscardComposition = (!insert || _swallowIme) && _strategy == Strategy.PhysicalImeReset;
        UpdateStatus();
    }

    void CycleStrategy()
    {
        _strategy = (Strategy)(((int)_strategy + 1) % Enum.GetValues<Strategy>().Length);
        InputMethod.SetIsInputMethodEnabled(Editor.TextArea, true);
        ApplyMode();
        Add($"── strategy = {_strategy}");
    }

    void UpdateStatus()
    {
        var mode = _vim.Prompt is { } prompt ? $"HOP 패턴: {prompt}▏" : _vim.Hop != null ? "HOP" : _vim.Mode switch
        {
            VimMode.Insert => "INSERT",
            VimMode.Visual => "VISUAL",
            VimMode.VisualLine => "VISUAL LINE",
            _ => "NORMAL",
        };
        var pending = _vim.Pending is { Length: > 0 } p ? $" {p}" : "";
        // The vim mode line stays (an editor needs it); debug details live in the log panel.
        var file = _current is { } b ? $"  ·  {(b.Path is { } path ? Relative(path) : b.Name)}{(b.IsModified ? " ●" : "")}" : "";
        Status.Text = $"{mode}{pending}{file}";
        LogInfo.Text = $"전략 {_strategy} (F2로 변경) · IME {(InputMethod.GetIsInputMethodEnabled(Editor.TextArea) ? "on" : "off")}"
            + $" · {(OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsWindows() ? "Windows" : "other")}";
    }

    bool _closeConfirmed;

    /// Unsaved buffers: ask before quitting (save all / quit anyway / cancel).
    void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        var unsaved = _buffers.Where(b => b.IsModified).ToList();
        if (_closeConfirmed || unsaved.Count == 0) return;
        e.Cancel = true;
        ShowChoices($"저장하지 않은 버퍼가 {unsaved.Count}개 있어요: {string.Join(", ", unsaved.Select(b => b.Name))}",
        [
            new(() => "취소", () => { }),
            new(() => "모두 저장하고 종료", () =>
            {
                if (!SaveAll(unsaved)) return;
                _closeConfirmed = true;
                Close();
            }),
            new(() => "저장하지 않고 종료", () =>
            {
                _closeConfirmed = true;
                Close();
            }),
        ]);
    }

    /// Saves each buffer; stops (false) at a [No Name], showing it so the user can name it, or at a failed write.
    bool SaveAll(List<EditorBuffer> unsaved)
    {
        foreach (var buffer in unsaved)
        {
            if (buffer.Path == null)
            {
                Toast($"{buffer.Name}은 파일 이름이 없어요. 먼저 저장해 주세요", error: true);
                ShowBuffer(buffer);
                return false;
            }
            if (!TrySave(() => buffer.Save(), "저장")) return false;
        }
        return true;
    }

    void Add(string line)
    {
        _log.Add(line);
        if (_log.Count > MaxLog) _log.RemoveAt(0);
        Log.ScrollIntoView(_log.Count - 1);
    }

    /// null → ∅; control chars as \uXXXX so Esc, Ctrl chords and empty strings are visible in the log.
    static string Show(string? s) =>
        s == null ? "∅" : string.Concat(s.Select(c => char.IsControl(c) ? $"\\u{(int)c:x4}" : c.ToString()));

    async void OnCopyLog(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is { } cb) await cb.SetTextAsync(string.Join('\n', _log));
        Editor.TextArea.Focus();
    }

    void OnClearLog(object? sender, RoutedEventArgs e)
    {
        _log.Clear();
        Editor.TextArea.Focus();
    }
}
