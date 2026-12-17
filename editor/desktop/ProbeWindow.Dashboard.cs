using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using EditorCore;

namespace EditorDesktop;

/// Start-up dashboard over the editor cell: for now only the weather block of the nvim dashboard
/// (weather / dust / moon pixel icons, details, other places). Esc or Enter closes it; showing any buffer closes it too.
public partial class ProbeWindow
{
    WeatherReport? _report;
    int _weatherGeneration;

    void InitDashboard()
    {
        ActualThemeVariantChanged += (_, _) =>
        {
            if (Dashboard.IsVisible) BuildDashboard();
        };
        ShowDashboard();
    }

    async void ShowDashboard()
    {
        _vim.Handle(VimKey.Esc); // insert mode would let typed text into the hidden document
        SetDashboardVisible(true);
        Editor.TextArea.Focus();
        var places = _settings.WeatherPlaces ?? [];
        _report = null;
        BuildDashboard();
        if (places.Count == 0) return;
        var generation = ++_weatherGeneration;
        var report = await WeatherService.Fetch(places);
        if (generation != _weatherGeneration) return; // a newer fetch started meanwhile
        _report = report;
        ApplyWeatherScene(report, places[0].Name);
        if (Dashboard.IsVisible) BuildDashboard();
    }

    void HideDashboard()
    {
        if (!Dashboard.IsVisible) return;
        SetDashboardVisible(false);
        Editor.TextArea.Focus();
    }

    void SetDashboardVisible(bool show)
    {
        Dashboard.IsVisible = show;
        EditorPane.Classes.Set("dashboard", show); // backdrop through the editor pane, editor text hidden
        RefreshFrameTitles();
    }

    /// Keys while the dashboard covers the editor: Esc / Enter close it, Space starts a leader map (Space ff/fb/cd),
    /// everything else is dropped so nothing edits the hidden buffer. Returns true when the key was dealt with here.
    bool OnDashboardKey(KeyEventArgs e)
    {
        if (e.Key == Key.Space || _vim.Pending != "") return false;
        if (e.Key is Key.Escape or Key.Enter && e.KeyModifiers == KeyModifiers.None) HideDashboard();
        e.Handled = true;
        return true;
    }

    void BuildDashboard()
    {
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var places = _settings.WeatherPlaces ?? [];
        var body = DashboardBody.Children;
        body.Clear();
        if (places.Count == 0)
        {
            body.Add(Line(dark, ("날씨 지점이 없어요. settings.json의 WeatherPlaces에 넣어 주세요", "Muted")));
            return;
        }
        if (_report is not { } report)
        {
            body.Add(Line(dark, ("날씨 불러오는 중…", "Muted")));
            return;
        }
        var air = report.Air[0];
        if (report.Main is { } main)
        {
            var kind = WeatherArt.FromWwo(main.WwoCode);
            var waxing = WeatherArt.IsWaxing(main.MoonPhase);
            var moonName = WeatherArt.MoonNames.TryGetValue(main.MoonPhase, out var n) ? n : main.MoonPhase;
            var icons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 56, HorizontalAlignment = HorizontalAlignment.Center };
            icons.Children.Add(IconColumn(WeatherArt.WeatherIcon(kind), dark,
                (WeatherArt.Name(kind), WeatherArt.NameKey(kind)), (" ", null), ($"{main.Temp:0}°C", WeatherArt.TempKey(main.Temp))));
            icons.Children.Add(air is { } a
                ? IconColumn(WeatherArt.DustIcon(a.Pm10, a.Pm25), dark, ("미세먼지 ", null), WeatherArt.WorstGrade(a.Pm10, a.Pm25))
                : IconColumn(WeatherArt.DustIconUnknown(), dark, ("미세먼지 정보 없음", "Muted")));
            icons.Children.Add(IconColumn(WeatherArt.MoonIcon(main.MoonIllumination / 100, waxing), dark,
                ($"{moonName} {main.MoonIllumination:0}%", "WeatherMoon")));
            body.Add(icons);
            var details = new StackPanel { Margin = new Thickness(0, 24, 0, 0), Spacing = 2 };
            details.Children.Add(Line(dark, (places[0].Name, "Muted")));
            details.Children.Add(Line(dark, ($"체감 {main.FeelsLike:0}°C", null), Sep, ($"습도 {main.Humidity}%", null), Sep, ($"바람 {main.WindKmph}km/h", null)));
            if (air != null)
            {
                var (g10, g25) = (WeatherArt.Grades[WeatherArt.Pm10Grade(air.Pm10)], WeatherArt.Grades[WeatherArt.Pm25Grade(air.Pm25)]);
                details.Children.Add(Line(dark, ($"미세먼지 {air.Pm10:0} ", null), g10, Sep, ($"초미세먼지 {air.Pm25:0} ", null), g25));
            }
            body.Add(details);
        }
        else body.Add(Line(dark, ("날씨 정보 없음", "Muted")));
        if (places.Count > 1) body.Add(OthersTable(places, report, dark));
    }

    static readonly (string, string?) Sep = ("   ·   ", "Muted");

    /// Place | weather temp | 미세 N grade | 초미세 N grade, columns aligned.
    Grid OthersTable(List<WeatherPlace> places, WeatherReport report, bool dark)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto,Auto"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 24, 0, 0) };
        for (var r = 0; r < places.Count - 1; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var cells = new List<TextBlock> { Line(dark, (places[r + 1].Name, null)) };
            if (report.Others[r] is { } w)
            {
                var kind = WeatherArt.FromWmo(w.WmoCode);
                var temp = Math.Floor(w.Temp + 0.5);
                cells.Add(Line(dark, (WeatherArt.Name(kind), WeatherArt.NameKey(kind)), (" ", null), ($"{temp}°C", WeatherArt.TempKey(temp))));
            }
            else cells.Add(Line(dark, ("날씨 정보 없음", "Muted")));
            if (report.Air[r + 1] is { } air)
            {
                cells.Add(Line(dark, ($"미세 {air.Pm10:0} ", null), WeatherArt.Grades[WeatherArt.Pm10Grade(air.Pm10)]));
                cells.Add(Line(dark, ($"초미세 {air.Pm25:0} ", null), WeatherArt.Grades[WeatherArt.Pm25Grade(air.Pm25)]));
            }
            for (var c = 0; c < cells.Count; c++)
            {
                cells[c].HorizontalAlignment = HorizontalAlignment.Left;
                cells[c].Margin = new Thickness(0, 1, c < 3 ? 28 : 0, 1);
                Grid.SetRow(cells[c], r);
                Grid.SetColumn(cells[c], c);
                grid.Children.Add(cells[c]);
            }
        }
        return grid;
    }

    StackPanel IconColumn(string?[,] icon, bool dark, params (string Text, string? Key)[] label)
    {
        var column = new StackPanel { Spacing = 12 };
        column.Children.Add(new PixelIcon(icon, dark) { HorizontalAlignment = HorizontalAlignment.Center });
        column.Children.Add(Line(dark, label));
        return column;
    }

    /// One centered line of runs; key = a WeatherArt color key, "Muted" or null (default text color).
    TextBlock Line(bool dark, params (string Text, string? Key)[] parts)
    {
        var muted = this.TryFindResource("Muted", ActualThemeVariant, out var m) && m is IBrush mb ? mb : Brushes.Gray;
        var text = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 14 };
        foreach (var (s, key) in parts)
            text.Inlines!.Add(new Run(s) { Foreground = key switch { null => null, "Muted" => muted, _ => WeatherPalette.Brush(key, dark) } });
        return text;
    }
}
