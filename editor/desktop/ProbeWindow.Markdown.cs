using Avalonia.Controls;
using Avalonia.Media;

namespace EditorDesktop;

/// Markdown styling in the editor (E24 test version, editor/docs/rendering.md): headings, bold / italic, inline code,
/// fenced code blocks, list markers, indent guides and link URL concealing (E25). Only for markdown buffers; the
/// palette toggles it. The caret line and selected lines always show their source (anti-conceal).
public partial class ProbeWindow
{
    bool _markdownOn = true;
    int _revealedLine;

    void InitMarkdown()
    {
        var model = new MarkdownModel(() => _markdownOn && _current is { } b && IsMarkdown(b));
        var area = Editor.TextArea;
        var view = area.TextView;
        model.Revealed = line => line == area.Caret.Line || SelectionCovers(line);
        view.LineTransformers.Add(new MarkdownColorizer(model, ThemeBrush));
        view.BackgroundRenderers.Add(new MarkdownBackground(model, ThemeBrush));
        view.ElementGenerators.Add(new MarkdownConcealer(model));
        _vim.IsHidden = offset => model.IsConcealed(Editor.Document, offset);
        // Moving to another line hides the old line's URLs again and shows the new line's source.
        area.Caret.PositionChanged += (_, _) =>
        {
            if (area.Caret.Line == _revealedLine) return;
            RedrawLine(_revealedLine);
            _revealedLine = area.Caret.Line;
            RedrawLine(_revealedLine);
        };
        area.SelectionChanged += (_, _) => view.Redraw();
        ActualThemeVariantChanged += (_, _) => view.Redraw();
    }

    bool SelectionCovers(int line)
    {
        var selection = Editor.TextArea.Selection;
        return !selection.IsEmpty && line >= Math.Min(selection.StartPosition.Line, selection.EndPosition.Line)
                                  && line <= Math.Max(selection.StartPosition.Line, selection.EndPosition.Line);
    }

    void RedrawLine(int line)
    {
        var document = Editor.Document;
        if (line >= 1 && line <= document.LineCount) Editor.TextArea.TextView.Redraw(document.GetLineByNumber(line));
    }

    /// Space vw, like the user's nvim ToggleTextWrap (TIL/neovimConfig/init.lua): off by default, wraps at word
    /// boundaries (linebreak) and keeps the indentation on wrapped rows (breakindent). j / k already move by screen rows.
    void ToggleWrap()
    {
        Editor.Options.InheritWordWrapIndentation = true;
        Editor.WordWrap = !Editor.WordWrap;
        Toast(Editor.WordWrap ? "줄바꿈 켜짐" : "줄바꿈 꺼짐");
    }

    void ToggleLineNumbers()
    {
        Editor.ShowLineNumbers = !Editor.ShowLineNumbers;
        Toast(Editor.ShowLineNumbers ? "줄 번호 켜짐" : "줄 번호 꺼짐");
    }

    void ToggleMarkdown()
    {
        _markdownOn = !_markdownOn;
        Editor.TextArea.TextView.Redraw();
    }

    IBrush ThemeBrush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Gray;
}
