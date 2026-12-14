using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using EditorCore;

namespace EditorDesktop;

/// Logs every key/text event the editor sees and runs a two-mode (normal/insert, hjkl) vim subset,
/// so IME behaviour can be judged per OS and per Strategy. The real engine is stage 3 (editor/docs/vim.ai.md).
public partial class ProbeWindow : Window
{
    const int MaxLog = 300;
    readonly ObservableCollection<string> _log = [];
    bool _insert;
    Strategy _strategy = Strategy.Physical;
    readonly PreeditInputMethodClient _ime;

    public ProbeWindow()
    {
        InitializeComponent();
        Log.ItemsSource = _log;
        Editor.Text = "hello world\n한글 입력 테스트 문장이에요.\nThe quick brown fox\n\n마지막 줄";
        var area = Editor.TextArea;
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
        Opened += (_, _) =>
        {
            SetMode(insert: false);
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
        var vim = KeyNormalizer.ToVim(e, _strategy);
        if (vim != null) Add($"  → {vim}");
        if (_insert)
        {
            if (vim == VimKey.Esc)
            {
                SetMode(insert: false);
                MoveCaret(0, -1); // vim steps back one char when leaving insert
                e.Handled = true;
            }
            return;
        }
        if (vim == null)
        {
            // Normal mode edits nothing: let only navigation keys and Cmd/Win shortcuts through.
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Meta) && !IsNavigation(e.Key)) e.Handled = true;
            return;
        }
        e.Handled = true;
        switch (vim)
        {
            case "h": MoveCaret(0, -1); break;
            case "l": MoveCaret(0, 1); break;
            case "j": MoveCaret(1, 0); break;
            case "k": MoveCaret(-1, 0); break;
            case "i": SetMode(insert: true); break;
            default: Add("  (unmapped)"); break;
        }
    }

    void OnTextInput(object? sender, TextInputEventArgs e)
    {
        Add($"TextInput \"{Show(e.Text)}\"{(e.Handled ? " (already handled)" : "")}");
        if (_insert) return;
        e.Handled = true;
        Add("  blocked (normal mode)");
    }

    static bool IsNavigation(Key key) => key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown;

    void MoveCaret(int lines, int columns)
    {
        var caret = Editor.TextArea.Caret;
        var doc = Editor.Document;
        var line = Math.Clamp(caret.Line + lines, 1, doc.LineCount);
        var length = doc.GetLineByNumber(line).Length;
        // Normal mode sits on a char, never past the last one; insert may sit after it.
        var maxColumn = _insert ? length + 1 : Math.Max(1, length);
        caret.Line = line;
        caret.Column = Math.Clamp(caret.Column + columns, 1, maxColumn);
        caret.BringCaretToView();
    }

    void SetMode(bool insert)
    {
        _insert = insert;
        Editor.TextArea.OverstrikeMode = !insert; // block caret in normal mode
        if (_strategy == Strategy.PhysicalImeOff) InputMethod.SetIsInputMethodEnabled(Editor.TextArea, insert);
        _ime.DiscardComposition = !insert && _strategy == Strategy.PhysicalImeReset;
        UpdateStatus();
    }

    void CycleStrategy()
    {
        _strategy = (Strategy)(((int)_strategy + 1) % Enum.GetValues<Strategy>().Length);
        InputMethod.SetIsInputMethodEnabled(Editor.TextArea, true);
        SetMode(_insert);
        Add($"── strategy = {_strategy}");
    }

    void UpdateStatus() =>
        Status.Text = $"{(_insert ? "INSERT" : "NORMAL")}  ·  전략 {_strategy} (F2로 변경)  ·  IME {(InputMethod.GetIsInputMethodEnabled(Editor.TextArea) ? "on" : "off")}"
            + $"  ·  {(OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsWindows() ? "Windows" : "other")}";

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
