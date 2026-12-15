using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace RssDesktop;

/// Text look of one panel. Family "" = the window font (comma list = fallbacks); Spacing = letter spacing in px;
/// LineHeight = multiple of Size, 0 = automatic.
sealed record PanelFont(string Family, double Size, double Spacing, double LineHeight);

partial class MainWindow
{
    static readonly PanelFont FeedFontDefault = new("", 14, 0, 0);
    static readonly PanelFont ListFontDefault = new("", 14, 0, 0);
    static readonly PanelFont BodyFontDefault = new("RIDIBatang, Pretendard, Malgun Gothic", 15, 0, 1.75);

    /// Feed tree, entry list (titles; meta line keeps its small size), reader (body size/line height; the title and
    /// comments take only the family and letter spacing).
    void ApplyFonts()
    {
        var body = _settings.BodyFont ?? BodyFontDefault;
        SetFont(FeedTree, _settings.FeedFont ?? FeedFontDefault, true);
        SetFont(EntryList, _settings.ListFont ?? ListFontDefault, true);
        SetFont(EntryBody, body, true);
        SetFont(EntryTitle, body, false);
        SetFont(CommentsList, body, false);
    }

    // Inherited text properties, so setting them on the panel reaches its rows unless a row sets its own.
    static void SetFont(Control c, PanelFont f, bool size)
    {
        if (f.Family.Trim() == "") c.ClearValue(TextElement.FontFamilyProperty);
        else c.SetValue(TextElement.FontFamilyProperty, new FontFamily(f.Family));
        TextBlock.SetLetterSpacing(c, f.Spacing);
        if (!size) return;
        TextElement.SetFontSize(c, f.Size);
        if (f.LineHeight > 0) TextBlock.SetLineHeight(c, f.Size * f.LineHeight);
        else c.ClearValue(TextBlock.LineHeightProperty);
    }

    /// Settings flyout → window with one editor per panel; changes show live, saved on close.
    async void OnOpenFonts(object? sender, RoutedEventArgs e)
    {
        SettingsButton.Flyout?.Hide();
        var fonts = FontManager.Current.SystemFonts.Select(f => f.Name).Distinct().Order().ToList();
        var panel = new StackPanel { Spacing = 18, Margin = new Thickness(20) };
        panel.Children.Add(FontEditor("피드 패널", _settings.FeedFont ?? FeedFontDefault, FeedFontDefault, fonts,
            f => _settings = _settings with { FeedFont = f }));
        panel.Children.Add(FontEditor("글 목록 패널", _settings.ListFont ?? ListFontDefault, ListFontDefault, fonts,
            f => _settings = _settings with { ListFont = f }));
        panel.Children.Add(FontEditor("본문 패널", _settings.BodyFont ?? BodyFontDefault, BodyFontDefault, fonts,
            f => _settings = _settings with { BodyFont = f }));
        var win = new Window
        {
            Title = "글꼴 · 자간 · 줄 간격", Width = 480, SizeToContent = SizeToContent.Height, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = FontFamily, Content = panel,
        };
        win.Closed += (_, _) => SaveSettings();
        await win.ShowDialog(this);
    }

    Control FontEditor(string title, PanelFont current, PanelFont def, List<string> fonts, Action<PanelFont> store)
    {
        var family = new AutoCompleteBox
        {
            ItemsSource = fonts, FilterMode = AutoCompleteFilterMode.Contains, Text = current.Family,
            PlaceholderText = "기본 글꼴 (쉼표로 대체 글꼴)", HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        NumericUpDown Num(double v, double min, double max, double step, string format) => new()
        {
            Value = (decimal)v, Minimum = (decimal)min, Maximum = (decimal)max, Increment = (decimal)step,
            FormatString = format, HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        var size = Num(current.Size, 8, 40, 1, "0.#");
        var spacing = Num(current.Spacing, -2, 6, 0.1, "0.0");
        var line = Num(current.LineHeight, 0, 3, 0.05, "0.00");

        void Changed()
        {
            store(new PanelFont(family.Text ?? "", (double)(size.Value ?? (decimal)def.Size),
                (double)(spacing.Value ?? 0), (double)(line.Value ?? 0)));
            ApplyFonts();
        }
        family.TextChanged += (_, _) => Changed();
        size.ValueChanged += (_, _) => Changed();
        spacing.ValueChanged += (_, _) => Changed();
        line.ValueChanged += (_, _) => Changed();

        var reset = new Button { Content = "기본값", HorizontalAlignment = HorizontalAlignment.Right };
        reset.Click += (_, _) =>
        {
            family.Text = def.Family;
            size.Value = (decimal)def.Size;
            spacing.Value = (decimal)def.Spacing;
            line.Value = (decimal)def.LineHeight;
        };

        var grid = new Grid { ColumnDefinitions = new("160,*"), RowDefinitions = new("Auto,Auto,Auto,Auto"), RowSpacing = 6 };
        string[] labels = ["글꼴", "크기", "자간 (px)", "줄 간격 (배, 0 = 자동)"];
        Control[] editors = [family, size, spacing, line];
        for (var i = 0; i < labels.Length; i++)
        {
            var label = new TextBlock { Text = labels[i], VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(label, i);
            Grid.SetRow(editors[i], i);
            Grid.SetColumn(editors[i], 1);
            grid.Children.Add(label);
            grid.Children.Add(editors[i]);
        }
        var head = new DockPanel();
        DockPanel.SetDock(reset, Dock.Right);
        head.Children.Add(reset);
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
        return new StackPanel { Spacing = 8, Children = { head, grid } };
    }
}
