using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace EditorDesktop;

/// Tree guide lines of one buffer-list row, drawn as pixel-snapped rects instead of box-drawing glyphs so the verticals
/// run unbroken from row to row (the row template extends this control over the item padding with a negative margin).
/// Prefix is BufferRow.Prefix: one 2-char cell per ancestor level, "│ " / "  " and a last "├ " / "└ ".
public sealed class TreeGuide : Control
{
    public const double Cell = 20;
    const double Twistie = 10; // line x inside a cell: under the parent's chevron (row content starts 4px after the guide)

    public static readonly StyledProperty<string?> PrefixProperty = AvaloniaProperty.Register<TreeGuide, string?>(nameof(Prefix));
    public static readonly StyledProperty<bool> FolderProperty = AvaloniaProperty.Register<TreeGuide, bool>(nameof(Folder));
    public static readonly StyledProperty<IBrush?> StrokeProperty = AvaloniaProperty.Register<TreeGuide, IBrush?>(nameof(Stroke));

    static TreeGuide()
    {
        AffectsMeasure<TreeGuide>(PrefixProperty);
        AffectsRender<TreeGuide>(PrefixProperty, FolderProperty, StrokeProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<TreeGuide>(false);
    }

    public string? Prefix { get => GetValue(PrefixProperty); set => SetValue(PrefixProperty, value); }
    public bool Folder { get => GetValue(FolderProperty); set => SetValue(FolderProperty, value); }
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new((Prefix?.Length ?? 0) / 2 * Cell, 0);

    public override void Render(DrawingContext context)
    {
        if (Stroke is not { } brush || Prefix is not { Length: >= 2 } prefix) return;
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        double Snap(double v) => Math.Round(v * scale) / scale;
        var thick = Math.Max(1, Math.Round(scale)) / scale;
        var height = Bounds.Height;
        var mid = Snap(height / 2);
        for (var i = 0; i < prefix.Length / 2; i++)
        {
            var (c, x) = (prefix[i * 2], Snap(i * Cell + Twistie));
            if (c is '│' or '├') context.FillRectangle(brush, new Rect(x, 0, thick, height));
            else if (c == '└') context.FillRectangle(brush, new Rect(x, 0, thick, mid + thick));
            // Stub ends at the child's chevron slot (folders) or just before its icon (files).
            if (c is '├' or '└') context.FillRectangle(brush, new Rect(x, mid, (i + 1) * Cell + (Folder ? 3 : 15) - x, thick));
        }
    }
}
