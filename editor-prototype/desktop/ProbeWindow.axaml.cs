using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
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
    Strategy _strategy = Strategy.PhysicalImeReset;

    public ProbeWindow()
    {
        InitializeComponent();
        Log.ItemsSource = _log;
        Editor.Text = "hello world\n한글 입력 테스트 문장이에요.\nThe quick brown fox jumps over the lazy dog.\n\nfoo.bar(baz, qux) // punctuation\n마지막 줄";
        var area = Editor.TextArea;
        _vim = new VimEngine(new AvaloniaEditBuffer(area));
        _vim.Changed += OnVimChanged;
        area.TextView.BackgroundRenderers.Add(new HopRenderer(_vim));
        // Tunnel + handledEventsToo: see each event before AvaloniaEdit does, even ones something already handled.
        area.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        area.AddHandler(KeyUpEvent, (_, e) => Add($"KeyUp     key={e.Key} phys={e.PhysicalKey}"), RoutingStrategies.Tunnel, handledEventsToo: true);
        area.AddHandler(TextInputEvent, OnTextInput, RoutingStrategies.Tunnel, handledEventsToo: true);
        // Shows whether IME text actually landed in the document.
        Editor.Document.Changed += (_, e) => Add($"DocChange -{e.RemovalLength} +\"{Show(e.InsertedText.Text)}\"");
        _ime = new PreeditInputMethodClient(area);
        _ime.PreeditChanged += text => Add($"Preedit   \"{Show(text)}\"");
        _ime.CompositionDiscarded += text => Add($"Preedit   \"{Show(text)}\" reset (normal mode)");
        new ImeIndicator(area).Changed += korean => Add($"ImeState  {(korean ? "한" : "A")}");
        InitPalette();
        Opened += (_, _) =>
        {
            ApplyMode();
            Editor.Focus();
        };
    }

    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        Add($"KeyDown   key={e.Key} phys={e.PhysicalKey} sym={Show(e.KeySymbol)} text={Show(e.KeyText)} alt={Show(e.AlternateKeyText)} "
            + $"mods={e.KeyModifiers}{(e.Handled ? " (already handled)" : "")}");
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
        if (vim != null) Add($"  → {vim}");
        if (vim != null && _vim.Handle(vim))
        {
            e.Handled = true;
            return;
        }
        // Outside insert mode nothing edits the text: let only navigation keys and Cmd/Win shortcuts through.
        if (_vim.Mode != VimMode.Insert && !e.KeyModifiers.HasFlag(KeyModifiers.Meta) && !IsNavigation(e.Key)) e.Handled = true;
    }

    void OnTextInput(object? sender, TextInputEventArgs e)
    {
        Add($"TextInput \"{Show(e.Text)}\"{(e.Handled ? " (already handled)" : "")}");
        if (_vim.Mode == VimMode.Insert) return;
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
        _ime.DiscardComposition = !insert && _strategy == Strategy.PhysicalImeReset;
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
        Status.Text = $"{mode}{pending}  ·  전략 {_strategy} (F2로 변경)  ·  IME {(InputMethod.GetIsInputMethodEnabled(Editor.TextArea) ? "on" : "off")}"
            + $"  ·  {(OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsWindows() ? "Windows" : "other")}";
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
        Editor.Focus();
    }

    void OnClearLog(object? sender, RoutedEventArgs e)
    {
        _log.Clear();
        Editor.Focus();
    }
}
