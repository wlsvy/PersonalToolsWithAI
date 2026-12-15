using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace RssDesktop;

/// `t`: translation label at the pointer, over the article body and the comments (R59, R60):
///   text selected in the body or a comment → the selection translated
///   otherwise → the English word under the pointer: dictionary meanings, the word outlined with a thin dotted box
/// (`T` is the whole-article translation in the side panel.) The label stays after t is let go; moving off the word
/// (or, for a selection, moving the pointer), clicking, another key or leaving the window closes it. `yl` copies it.
/// The label sits right-below the pointer and flips left/up at the screen edge (Popup constraint adjustment).
partial class MainWindow
{
    Popup _tip = null!;
    TextBlock _tipText = null!;
    SelectableTextBlock? _hoverBlock; // body or comment block under the pointer
    Point _hoverAt;                   // pointer, relative to _hoverBlock
    Point _pointer, _tipAt;           // pointer, relative to the window; where the selection label opened
    (SelectableTextBlock Block, int Start, int Length)? _word; // the word shown
    bool _selectionTip;
    string? _tipResult; // the label's translation once it has arrived (yl copies it)
    CancellationTokenSource? _tipCts;

    void InitLookup()
    {
        _tipText = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 460, FontSize = 13, LineHeight = 20 };
        _tipText.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("Ink"));
        var border = new Border { Padding = new Thickness(10, 6), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Child = _tipText };
        border.Bind(Border.BackgroundProperty, this.GetResourceObservable("PlainBg"));
        border.Bind(Border.BorderBrushProperty, this.GetResourceObservable("Line"));
        _tip = new Popup { Placement = PlacementMode.Pointer, HorizontalOffset = 6, VerticalOffset = 14, Child = border };
        ReaderPane.Children.Add(_tip);
        AddHandler(PointerMovedEvent, OnLookupPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerPressedEvent, (_, _) => CloseTip(), RoutingStrategies.Tunnel, handledEventsToo: true);
        Deactivated += (_, _) => CloseTip();
    }

    void OnLookupPointer(object? sender, PointerEventArgs e)
    {
        _pointer = e.GetPosition(this);
        _hoverBlock = e.Source is SelectableTextBlock b && (b == EntryBody || b.Parent == CommentsList) ? b : null;
        if (_hoverBlock != null) _hoverAt = e.GetPosition(_hoverBlock);
        if (_selectionTip)
        {
            var d = _pointer - _tipAt;
            if (d.X * d.X + d.Y * d.Y > 64) CloseTip(); // a few px of jitter doesn't count as moving
        }
        else if (_word != null && WordUnderPointer() != _word) CloseTip();
    }

    /// Called first from OnShortcut: any key closes the label but t (repeating while held, or pressed again) and the
    /// y copy keys (so `yl` can copy it).
    void LookupKeyDown(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.None && (e.PhysicalKey == PhysicalKey.T || _keyPrefix == "y" || _keyPrefix == null && e.KeySymbol == "y")) return;
        CloseTip();
    }

    /// The `t` shortcut.
    void TranslateHere()
    {
        if (!SelectionTip()) LookupWord();
    }

    (SelectableTextBlock, int, int)? WordUnderPointer() =>
        _hoverBlock is { TextLayout: { } layout } b && layout.HitTestPoint(_hoverAt) is { IsInside: true } hit
        && WordAt(b.Text ?? "", hit.CharacterHit.FirstCharacterIndex) is (int start, int length) ? (b, start, length) : null;

    void LookupWord()
    {
        var word = WordUnderPointer();
        if (word == _word) return;
        CloseTip();
        _word = word;
        if (word is not ({ } block, var start, var length)) return;
        _ = ShowTip(block.Text!.Substring(start, length), () => Outline(block, start, length));
    }

    /// Selection in the body or a comment → translate it in the label. False → no selection there.
    bool SelectionTip()
    {
        if (_selectionTip) return true; // key repeat while t is held
        if (FocusManager?.GetFocusedElement() is not SelectableTextBlock { SelectedText: { Length: > 0 } text } b
            || (b != EntryBody && b.Parent != CommentsList)) return false;
        CloseTip();
        _selectionTip = true;
        _tipAt = _pointer;
        _ = ShowTip(text);
        return true;
    }

    async Task ShowTip(string text, Action? opened = null)
    {
        var cts = _tipCts = new CancellationTokenSource();
        _tipText.Text = _selectionTip ? "번역 중…" : "…";
        _tip.IsOpen = true;
        opened?.Invoke();
        string result;
        try { result = await Translator.Translate(text.Trim(), cts.Token); }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { return; }
        catch (Exception e) { result = "(번역 실패: " + e.Message + ")"; }
        if (cts.IsCancellationRequested) return;
        _tipText.Text = result;
        _tipResult = result.StartsWith("(번역 실패") ? null : result;
    }

    /// Thin dotted box around the word, as an adorner over its text block (scrolls with it, takes no input).
    void Outline(SelectableTextBlock block, int start, int length)
    {
        if (block.TextLayout is not { } layout) return;
        var canvas = new Canvas { IsHitTestVisible = false };
        foreach (var r in layout.HitTestTextRange(start, length)) // one rect per line if the word wraps
        {
            var box = new Rectangle
            {
                Width = r.Width + 4, Height = r.Height, RadiusX = 2, RadiusY = 2,
                StrokeThickness = 1, StrokeDashArray = new AvaloniaList<double> { 1, 2 },
            };
            box.Bind(Shape.StrokeProperty, this.GetResourceObservable("Muted"));
            Canvas.SetLeft(box, r.X - 2);
            Canvas.SetTop(box, r.Y);
            canvas.Children.Add(box);
        }
        AdornerLayer.SetAdorner(block, canvas);
    }

    void CloseTip()
    {
        _tipCts?.Cancel();
        _tipCts = null;
        _tip.IsOpen = false;
        if (_word is ({ } block, _, _)) AdornerLayer.SetAdorner(block, null);
        _word = null;
        _selectionTip = false;
        _tipResult = null;
    }

    /// The English word (letters, inner ' or -) around index i as (start, length), or null when i isn't on a Latin letter.
    internal static (int Start, int Length)? WordAt(string text, int i)
    {
        static bool L(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
        bool Inner(int j) => j > 0 && j + 1 < text.Length && text[j] is '\'' or '’' or '-' && L(text[j - 1]) && L(text[j + 1]);
        if (i < 0 || i >= text.Length || !L(text[i])) return null;
        var (s, e) = (i, i);
        while (s > 0 && (L(text[s - 1]) || Inner(s - 1))) s--;
        while (e + 1 < text.Length && (L(text[e + 1]) || Inner(e + 1))) e++;
        return (s, e - s + 1);
    }
}
