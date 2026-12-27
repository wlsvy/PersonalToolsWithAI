using Avalonia;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;

namespace EditorDesktop;

/// AvaloniaEdit 12.0's own IME client ignores preedit (SupportsPreedit => false, empty SetPreeditText), so Hangul
/// being composed stays invisible until it is committed. This client takes its place and draws the preedit inline
/// at the caret without touching the document, so composing adds no undo entries.
/// CursorRectangle / SurroundingText / Selection follow AvaloniaEdit's TextArea.TextAreaTextInputMethodClient (MIT).
sealed class PreeditInputMethodClient : TextInputMethodClient
{
    readonly TextArea _area;
    readonly PreeditGenerator _generator = new();
    bool _shifting;
    bool _shifted; // the drawn caret currently sits after the preedit

    public PreeditInputMethodClient(TextArea area)
    {
        _area = area;
        area.TextView.ElementGenerators.Add(_generator);
        area.Caret.PositionChanged += (_, _) =>
        {
            if (_shifting) return; // drawing-only move: the IME must not hear about it (it could cancel the composition)
            RaiseCursorRectangleChanged();
            RaiseSurroundingTextChanged();
            RaiseSelectionChanged();
        };
        // Instance handlers run after AvaloniaEdit's class handler, so this overrides the client it set.
        area.AddHandler(InputElement.TextInputMethodClientRequestedEvent, (_, e) =>
        {
            if (!area.IsReadOnly) e.Client = this;
        });
    }

    /// Raised with the new preedit (null when cleared).
    public event Action<string?>? PreeditChanged;

    public override Visual TextViewVisual => _area;

    public override bool SupportsPreedit => true;

    public override bool SupportsSurroundingText => true;

    public override Rect CursorRectangle
    {
        get
        {
            if (_area.TextView.TransformToVisual(_area) is not { } transform) return default;
            var rect = _area.Caret.CalculateCaretRectangle().TransformToAABB(transform);
            var scroll = _area.TextView.ScrollOffset;
            return rect.WithX(rect.X - scroll.X).WithY(rect.Y - scroll.Y);
        }
    }

    public override string SurroundingText
    {
        get
        {
            var line = _area.Document.GetLineByNumber(_area.Caret.Line);
            return _area.Document.GetText(line.Offset, line.Length);
        }
    }

    public override TextSelection Selection
    {
        get => new(_area.Caret.Position.Column, _area.Caret.Position.Column + _area.Selection.Length);
        set
        {
            var selection = _area.Selection;
            if (selection.StartPosition.Line == 0) return;
            _area.Selection = selection.StartSelectionOrSetEndpoint(
                new TextViewPosition(selection.StartPosition.Line, value.Start),
                new TextViewPosition(selection.StartPosition.Line, value.End));
        }
    }

    bool _discardComposition;

    /// When set (outside insert mode, or while swallowing the key that entered insert mode), any existing or newly
    /// started composition is discarded and reset at once so normal mode never accumulates composing jamo.
    public bool DiscardComposition
    {
        get => _discardComposition;
        set
        {
            _discardComposition = value;
            if (value) Discard();
        }
    }

    /// Raised when a composition was reset because DiscardComposition is set.
    public event Action<string>? CompositionDiscarded;

    /// Unconditionally drops any composing jamo without writing to the document and resets the OS IME buffer.
    public void Discard()
    {
        if (_generator.Text is not { } text) return;
        ClearPreedit();
        CompositionDiscarded?.Invoke(text);
        RequestReset();
    }

    /// Esc in insert mode: writes the syllable being composed into the document and resets the OS IME buffer
    /// so zero composing jamo carries over into normal mode.
    public void CommitPreedit()
    {
        if (_generator.Text is not { } text)
        {
            if (OperatingSystem.IsMacOS()) RequestReset();
            return;
        }
        ClearPreedit();
        RequestReset(); // a commit the OS may send on reset arrives as TextInput, which normal mode blocks
        _area.Document.Insert(_area.Caret.Offset, text);
    }

    void ClearPreedit()
    {
        if (_generator.Text == null) return;
        _generator.Text = null;
        _area.TextView.Redraw();
        ShiftCaret();
        PreeditChanged?.Invoke(null);
    }

    public override void SetPreeditText(string? preeditText)
    {
        var text = string.IsNullOrEmpty(preeditText) ? null : preeditText;
        if (DiscardComposition && text != null)
        {
            CompositionDiscarded?.Invoke(text);
            RequestReset();
            text = null;
        }
        if (text == _generator.Text) return;
        _generator.Text = text;
        _generator.Offset = _area.Caret.Offset;
        _area.TextView.Redraw();
        ShiftCaret();
        PreeditChanged?.Invoke(text);
    }

    /// Draws the caret after the composing jamo (VisualColumn only; the document offset does not move) and back at the
    /// offset once the composition ends. ponytail: untested on macOS; if the caret double-shifts, drop the VisualColumn.
    void ShiftCaret()
    {
        var caret = _area.Caret;
        var pos = caret.Position;
        _shifting = true;
        try
        {
            if (_generator.Text != null)
            {
                _area.TextView.EnsureVisualLines();
                var element = _area.TextView.GetVisualLine(pos.Line)?.Elements.OfType<PreeditElement>().FirstOrDefault();
                if (element == null) return;
                caret.Position = new TextViewPosition(pos.Line, pos.Column, element.VisualColumn + element.VisualLength);
                _shifted = true;
            }
            else if (_shifted)
            {
                caret.Position = new TextViewPosition(pos.Line, pos.Column);
                _shifted = false;
            }
        }
        finally { _shifting = false; }
    }

    /// Inserts the preedit as an underlined, zero-document-length element at the caret offset.
    /// VisualLine supports zero-length elements (it stops re-asking generators at the same offset).
    sealed class PreeditGenerator : VisualLineElementGenerator
    {
        public string? Text;
        public int Offset;

        public override int GetFirstInterestedOffset(int startOffset) =>
            Text != null && Offset >= startOffset && Offset <= CurrentContext.VisualLine.LastDocumentLine.EndOffset ? Offset : -1;

        public override VisualLineElement ConstructElement(int offset) => new PreeditElement(Text!);
    }

    // String ctor only: AvaloniaEdit 12.0's CreateTextRun ignores the FormattedText ctor's value and throws on null Text.
    sealed class PreeditElement(string text) : FormattedTextElement(text, 0)
    {
        // TextRunProperties are assigned by VisualLine after construction, so the underline goes on here.
        public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context)
        {
            TextRunProperties.SetTextDecorations(TextDecorations.Underline);
            return base.CreateTextRun(startVisualColumn, context);
        }
    }
}
