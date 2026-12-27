using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace EditorDesktop;

/// Typography popup (E31, editor/docs/requirements.md): font, size, line spacing and left/right margin of the edit panel; font and letter
/// spacing of the system panels (buffer list, contents, images, status, palette). Changes apply live and are saved.
/// ponytail: AvaloniaEdit has no letter spacing, so the edit panel only gets font / size / line spacing;
/// system panels get no line spacing (their rows are spaced by padding).
public partial class ProbeWindow
{
    const string DefaultEditorFont = "RIDIBatang, Menlo, Consolas, monospace";
    const double DefaultEditorSize = 15, DefaultLineFactor = 1.0, DefaultLetterSpacing = 0, DefaultMargin = 6;

    FontFamily _defaultUiFont = null!;
    FontWeight _defaultUiWeight;
    FontStyle _defaultUiStyle;
    static readonly (string Name, string Label, FontWeight Weight)[] Weights =
        [("Normal", "보통", FontWeight.Normal), ("Medium", "중간", FontWeight.Medium), ("Bold", "굵게", FontWeight.Bold)];
    Style? _letterSpacingStyle;
    bool _buildingSettings;

    void InitTypography()
    {
        (_defaultUiFont, _defaultUiWeight, _defaultUiStyle) = (FontFamily, FontWeight, FontStyle);
        ApplyTypography();
        SettingsBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (KeyNormalizer.ResolveKey(e) == Key.Escape)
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
        Editor.FontWeight = WeightOf(_settings.EditorWeight, FontWeight.Normal);
        Editor.FontStyle = _settings.EditorItalic == true ? FontStyle.Italic : FontStyle.Normal;
        FontWeight = WeightOf(_settings.UiWeight, _defaultUiWeight);
        FontStyle = _settings.UiItalic == true ? FontStyle.Italic : _defaultUiStyle;
        var margin = _settings.EditorMargin ?? DefaultMargin;
        Editor.Padding = new Thickness(margin, 6, margin, 6);
        Editor.TextArea.TextView.Redraw();
        FontFamily = string.IsNullOrWhiteSpace(_settings.UiFont) ? _defaultUiFont : SafeFont(_settings.UiFont, null);
        if (_letterSpacingStyle != null) Styles.Remove(_letterSpacingStyle);
        _letterSpacingStyle = new Style(x => x.OfType<TextBlock>());
        _letterSpacingStyle.Setters.Add(new Setter(TextBlock.LetterSpacingProperty, _settings.UiLetterSpacing ?? DefaultLetterSpacing));
        Styles.Add(_letterSpacingStyle);
    }

    static FontWeight WeightOf(string? name, FontWeight fallback) => Weights.FirstOrDefault(w => w.Name == name) is { Name: not null } w ? w.Weight : fallback;

    FontFamily SafeFont(string? name, string? fallback)
    {
        try { return new FontFamily(string.IsNullOrWhiteSpace(name) ? fallback ?? "" : name); }
        catch (ArgumentException) { return new FontFamily(fallback ?? ""); }
    }

    void OpenSettings()
    {
        ClosePalette(focusEditor: false);
        CloseQuickChat(focusEditor: false);
        SearchBar.IsVisible = false;
        _vim.SearchPreview = null;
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
        Editor.TextArea.Focus();
    }

    void BuildSettings()
    {
        _buildingSettings = true;
        SettingsBody.Children.Clear();
        Heading("편집 패널");
        TextRow("글꼴", _settings.EditorFont ?? DefaultEditorFont, v => _settings.EditorFont = v == DefaultEditorFont ? null : v);
        StyleRow(_settings.EditorWeight ?? "Normal", _settings.EditorItalic == true, w => _settings.EditorWeight = w, i => _settings.EditorItalic = i);
        NumberRow("글자 크기", _settings.EditorFontSize ?? DefaultEditorSize, 8, 48, 1, v => _settings.EditorFontSize = v);
        NumberRow("줄 간격 (배율)", _settings.EditorLineHeight ?? DefaultLineFactor, 0.8, 3, 0.1, v => _settings.EditorLineHeight = v);
        NumberRow("좌우 여백", _settings.EditorMargin ?? DefaultMargin, 0, 200, 2, v => _settings.EditorMargin = v);
        Note("편집 패널은 자간을 지원하지 않아요 (에디터 컴포넌트의 한계).");
        Heading("시스템 패널 (버퍼 · 목차 · 이미지 · 상태 줄 · 팔레트)");
        TextRow("글꼴", _settings.UiFont ?? "", v => _settings.UiFont = string.IsNullOrWhiteSpace(v) ? null : v, "비우면 기본 글꼴");
        StyleRow(_settings.UiWeight ?? "Normal", _settings.UiItalic == true, w => _settings.UiWeight = w, i => _settings.UiItalic = i);
        NumberRow("자간", _settings.UiLetterSpacing ?? DefaultLetterSpacing, -1, 5, 0.1, v => _settings.UiLetterSpacing = v);
        Heading("타이핑 효과 (하단 앰비언트 발광)");
        var glow = TypingGlowConfig;
        ToggleRow("효과 켜기", glow.Enabled, "입력할 때 하단에 은은한 빛 번짐", v => { glow.Enabled = v; ApplyTypingGlow(); });
        ColorModeRow(glow.ColorMode, m => { glow.ColorMode = m; ApplyTypingGlow(); });
        NumberRow("밝기 (opacity)", glow.Opacity, 0.04, 0.50, 0.02, v => { glow.Opacity = v; ApplyTypingGlow(); });
        NumberRow("전체 퍼짐 배율", glow.SpreadScale, 0.5, 3.5, 0.1, v => { glow.SpreadScale = v; ApplyTypingGlow(); });
        NumberRow("가로 범위 배율", glow.HorizontalScale, 0.5, 3.0, 0.1, v => { glow.HorizontalScale = v; ApplyTypingGlow(); });
        NumberRow("세로 범위 배율", glow.VerticalScale, 0.5, 3.0, 0.1, v => { glow.VerticalScale = v; ApplyTypingGlow(); });
        NumberRow("최대 높이 (%)", Math.Round(glow.BandHeightFraction * 100), 25, 100, 5, v => { glow.BandHeightFraction = v / 100.0; ApplyTypingGlow(); });
        NumberRow("상승 시간 (ms)", glow.AttackMs, 20, 200, 10, v => { glow.AttackMs = (int)Math.Round(v); ApplyTypingGlow(); });
        NumberRow("감쇠 시간 (ms)", glow.DecayMs, 200, 2500, 50, v => { glow.DecayMs = (int)Math.Round(v); ApplyTypingGlow(); });
        ToggleRow("특수 키 색상", glow.SemanticKeys, "Enter(호박) · Backspace(산호) · Space(아이스 블루)", v => { glow.SemanticKeys = v; ApplyTypingGlow(); });
        ToggleRow("위치 기준", glow.UseCaretPosition, "커서 가로 위치 사용 (끄면 물리 키보드 위치)", v => { glow.UseCaretPosition = v; ApplyTypingGlow(); });
        var reset = new Button { Content = "기본값으로", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0), Focusable = false };
        reset.Click += (_, _) =>
        {
            (_settings.EditorFont, _settings.EditorFontSize, _settings.EditorLineHeight, _settings.EditorMargin) = (null, null, null, null);
            (_settings.UiFont, _settings.UiLetterSpacing) = (null, null);
            (_settings.EditorWeight, _settings.EditorItalic, _settings.UiWeight, _settings.UiItalic) = (null, null, null, null);
            _settings.TypingGlow = TypingGlowConfig.CreateDefault();
            ApplyTypography();
            ApplyTypingGlow();
            BuildSettings();
        };
        SettingsBody.Children.Add(reset);
        _buildingSettings = false;
    }

    void ToggleRow(string label, bool value, string content, Action<bool> set)
    {
        var check = new CheckBox { Content = content, IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
        check.IsCheckedChanged += (_, _) =>
        {
            if (_buildingSettings) return;
            set(check.IsChecked == true);
        };
        Grid.SetColumn(check, 1);
        Row(label).Children.Add(check);
    }

    static readonly TypingGlowColorMode[] GlowModes =
        [TypingGlowColorMode.AnalogousDrift, TypingGlowColorMode.LeftRightTemp, TypingGlowColorMode.RandomPastel];

    void ColorModeRow(TypingGlowColorMode mode, Action<TypingGlowColorMode> set)
    {
        var combo = new ComboBox
        {
            ItemsSource = GlowModes.Select(TypingGlowColorLabel).ToList(),
            SelectedIndex = Math.Max(0, Array.IndexOf(GlowModes, mode)),
            Width = 220,
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (_buildingSettings || combo.SelectedIndex < 0) return;
            set(GlowModes[combo.SelectedIndex]);
        };
        Grid.SetColumn(combo, 1);
        Row("색상 모드").Children.Add(combo);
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

    void StyleRow(string weight, bool italic, Action<string> setWeight, Action<bool> setItalic)
    {
        var combo = new ComboBox { ItemsSource = Weights.Select(w => w.Label).ToList(), SelectedIndex = Math.Max(0, Array.FindIndex(Weights, w => w.Name == weight)), Width = 110 };
        var check = new CheckBox { Content = "기울임", IsChecked = italic, Margin = new Thickness(12, 0, 0, 0) };
        combo.SelectionChanged += (_, _) =>
        {
            if (_buildingSettings || combo.SelectedIndex < 0) return;
            setWeight(Weights[combo.SelectedIndex].Name);
            ApplyTypography();
        };
        check.IsCheckedChanged += (_, _) =>
        {
            if (_buildingSettings) return;
            setItalic(check.IsChecked == true);
            ApplyTypography();
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(combo);
        panel.Children.Add(check);
        Grid.SetColumn(panel, 1);
        Row("굵기 · 기울임").Children.Add(panel);
    }

    void NumberRow(string label, double value, double min, double max, double step, Action<double> set)
    {
        var box = new NumericUpDown
        {
            Value = (decimal)value, Minimum = (decimal)min, Maximum = (decimal)max, Increment = (decimal)step,
            FormatString = step < 0.1 ? "0.00" : step < 1 ? "0.0" : "0", HorizontalAlignment = HorizontalAlignment.Left, Width = 140,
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
