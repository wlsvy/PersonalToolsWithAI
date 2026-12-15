using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace EditorDesktop;

/// Typography popup (E31, editor/docs/requirements.md): font, size and line spacing of the edit panel; font and letter
/// spacing of the system panels (buffer list, contents, images, status, palette). Changes apply live and are saved.
/// ponytail: AvaloniaEdit has no letter spacing, so the edit panel only gets font / size / line spacing;
/// system panels get no line spacing (their rows are spaced by padding).
public partial class ProbeWindow
{
    const string DefaultEditorFont = "RIDIBatang, Menlo, Consolas, monospace";
    const double DefaultEditorSize = 15, DefaultLineFactor = 1.0, DefaultLetterSpacing = 0;

    FontFamily _defaultUiFont = null!;
    Style? _letterSpacingStyle;
    bool _buildingSettings;

    void InitTypography()
    {
        _defaultUiFont = FontFamily;
        ApplyTypography();
        SettingsBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                CloseSettings();
                e.Handled = true;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// Sets every typography property from _settings (null = default). Safe to call at any time.
    void ApplyTypography()
    {
        Editor.FontFamily = SafeFont(_settings.EditorFont, DefaultEditorFont);
        Editor.FontSize = _settings.EditorFontSize ?? DefaultEditorSize;
        Editor.Options.LineHeightFactor = _settings.EditorLineHeight ?? DefaultLineFactor;
        Editor.TextArea.TextView.Redraw();
        FontFamily = string.IsNullOrWhiteSpace(_settings.UiFont) ? _defaultUiFont : SafeFont(_settings.UiFont, null);
        if (_letterSpacingStyle != null) Styles.Remove(_letterSpacingStyle);
        _letterSpacingStyle = new Style(x => x.OfType<TextBlock>());
        _letterSpacingStyle.Setters.Add(new Setter(TextBlock.LetterSpacingProperty, _settings.UiLetterSpacing ?? DefaultLetterSpacing));
        Styles.Add(_letterSpacingStyle);
    }

    FontFamily SafeFont(string? name, string? fallback)
    {
        try { return new FontFamily(string.IsNullOrWhiteSpace(name) ? fallback ?? "" : name); }
        catch (ArgumentException) { return new FontFamily(fallback ?? ""); }
    }

    void OpenSettings()
    {
        ClosePalette(focusEditor: false);
        Help.IsVisible = false;
        BuildSettings();
        SettingsBox.IsVisible = true;
        SettingsBody.Children.OfType<Grid>().SelectMany(g => g.Children).OfType<TextBox>().FirstOrDefault()?.Focus();
    }

    void CloseSettings()
    {
        if (!SettingsBox.IsVisible) return;
        SettingsBox.IsVisible = false;
        TrySave(_settings.Save, "설정 저장");
        Editor.Focus();
    }

    void BuildSettings()
    {
        _buildingSettings = true;
        SettingsBody.Children.Clear();
        Heading("편집 패널");
        TextRow("글꼴", _settings.EditorFont ?? DefaultEditorFont, v => _settings.EditorFont = v == DefaultEditorFont ? null : v);
        NumberRow("글자 크기", _settings.EditorFontSize ?? DefaultEditorSize, 8, 48, 1, v => _settings.EditorFontSize = v);
        NumberRow("줄 간격 (배율)", _settings.EditorLineHeight ?? DefaultLineFactor, 0.8, 3, 0.1, v => _settings.EditorLineHeight = v);
        Note("편집 패널은 자간을 지원하지 않아요 (에디터 컴포넌트의 한계).");
        Heading("시스템 패널 (버퍼 · 목차 · 이미지 · 상태 줄 · 팔레트)");
        TextRow("글꼴", _settings.UiFont ?? "", v => _settings.UiFont = string.IsNullOrWhiteSpace(v) ? null : v, "비우면 기본 글꼴");
        NumberRow("자간", _settings.UiLetterSpacing ?? DefaultLetterSpacing, -1, 5, 0.1, v => _settings.UiLetterSpacing = v);
        var reset = new Button { Content = "기본값으로", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0), Focusable = false };
        reset.Click += (_, _) =>
        {
            (_settings.EditorFont, _settings.EditorFontSize, _settings.EditorLineHeight) = (null, null, null);
            (_settings.UiFont, _settings.UiLetterSpacing) = (null, null);
            ApplyTypography();
            BuildSettings();
        };
        SettingsBody.Children.Add(reset);
        _buildingSettings = false;
    }

    void Heading(string text) =>
        SettingsBody.Children.Add(new TextBlock { Text = text, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 12, 0, 4) });

    void Note(string text) =>
        SettingsBody.Children.Add(new TextBlock { Text = text, FontSize = 12, Foreground = this.TryFindResource("Muted", ActualThemeVariant, out var m) && m is IBrush b ? b : Brushes.Gray, Margin = new Thickness(0, 2, 0, 0) });

    Grid Row(string label)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("130,*"), Margin = new Thickness(0, 3) };
        row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        SettingsBody.Children.Add(row);
        return row;
    }

    void TextRow(string label, string value, Action<string> set, string? watermark = null)
    {
        var box = new TextBox { Text = value, Watermark = watermark };
        box.TextChanged += (_, _) =>
        {
            if (_buildingSettings) return;
            set(box.Text ?? "");
            ApplyTypography();
        };
        Grid.SetColumn(box, 1);
        Row(label).Children.Add(box);
    }

    void NumberRow(string label, double value, double min, double max, double step, Action<double> set)
    {
        var box = new NumericUpDown
        {
            Value = (decimal)value, Minimum = (decimal)min, Maximum = (decimal)max, Increment = (decimal)step,
            FormatString = step < 1 ? "0.0" : "0", HorizontalAlignment = HorizontalAlignment.Left, Width = 140,
        };
        box.ValueChanged += (_, e) =>
        {
            if (_buildingSettings || e.NewValue is not { } v) return;
            set((double)v);
            ApplyTypography();
        };
        Grid.SetColumn(box, 1);
        Row(label).Children.Add(box);
    }
}
