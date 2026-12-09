using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RssDesktop;

partial class MainWindow
{
    void SaveSettings()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(_settings));
    }

    /// Weather scene behind translucent panels, or the OS acrylic/mica when turned off.
    async Task ApplyBackground()
    {
        if (_settings.Scene == "off")
        {
            Backdrop.IsVisible = false;
            foreach (var key in new[] { "Accent", "AccentSoft", "AccentInk" }) Resources.Remove(key);
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            TransparencyLevelHint = [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur];
            PlainLayer.IsVisible = ActualTransparencyLevel == WindowTransparencyLevel.None;
            WeatherChip.IsVisible = false;
            AiGlow.Background = null;
            return;
        }

        var scene = Backdrop.Scene;
        if (_settings.Scene == "auto")
        {
            try
            {
                var w = await WeatherService.Fetch(_settings.City);
                scene = w.Scene;
                WeatherLabel.Text = $"{SceneLook.Of(w.Scene).Icon}  {w.Place} · {SceneLook.Of(w.Scene).Label} · {w.Temperature:0}°";
                ToolTip.SetTip(WeatherChip, null);
            }
            catch (Exception e)
            {
                WeatherLabel.Text = "날씨를 가져오지 못했습니다";
                ToolTip.SetTip(WeatherChip, e.Message);
            }
        }
        else
        {
            scene = Enum.Parse<Scene>(_settings.Scene);
            WeatherLabel.Text = $"{SceneLook.Of(scene).Icon}  {SceneLook.Of(scene).Label} (고정)";
        }

        var look = SceneLook.Of(scene);
        TransparencyLevelHint = [];
        PlainLayer.IsVisible = true;
        Backdrop.Scene = scene;
        Backdrop.IsVisible = true;
        Application.Current!.RequestedThemeVariant = look.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        Resources["Accent"] = new SolidColorBrush(look.Accent);
        Resources["AccentSoft"] = new SolidColorBrush(look.AccentSoft);
        Resources["AccentInk"] = new SolidColorBrush(look.AccentInk);
        WeatherChip.Background = Acrylic(look);
        AiGlow.Background = Acrylic(look); // Claude panel's turning layer (Border.glow)
        WeatherChip.BorderBrush = new SolidColorBrush(WithAlpha(look.Accent, 0x66));
        WeatherLabel.Foreground = new SolidColorBrush(look.AccentInk);
        WeatherChip.IsVisible = true;
    }

    static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    /// Acrylic style: accent tint fading into the soft accent, like frosted glass.
    static LinearGradientBrush Acrylic(SceneLook look) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(WithAlpha(look.Accent, 0x48), 0), new GradientStop(WithAlpha(look.AccentSoft, 0xB0), 1) },
    };

    /// Grows the turning gradient layer to a square of the panel's diagonal (negative margins), so no corner shows through.
    void OnAiPanelSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        var (w, h) = (e.NewSize.Width, e.NewSize.Height);
        var d = Math.Sqrt(w * w + h * h);
        AiGlow.Margin = new Thickness(-(d - w) / 2, -(d - h) / 2);
    }

    async void OnSceneChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_backgroundReady || SceneBox.SelectedIndex < 0) return;
        _settings = _settings with { Scene = SceneModes[SceneBox.SelectedIndex] };
        SaveSettings();
        await ApplyBackground();
    }

    /// Opens a link in the browser/profile chosen in settings, or the OS default browser.
    async Task OpenLink(Uri uri)
    {
        if (!Browsers.TryOpen(_settings.Browser, _settings.BrowserProfile, uri)) await Launcher.LaunchUriAsync(uri);
    }

    void FillProfiles()
    {
        var profiles = Browsers.Profiles(_settings.Browser);
        ProfilePanel.IsVisible = _settings.Browser != "default";
        ProfileBox.ItemsSource = profiles;
        ProfileBox.SelectedItem = profiles.FirstOrDefault(p => p.Dir == _settings.BrowserProfile);
    }

    void OnBrowserChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_backgroundReady || BrowserBox.SelectedIndex < 0) return;
        var kind = Browsers.Kinds[BrowserBox.SelectedIndex];
        if (kind == _settings.Browser) return;
        // Profile folders differ per browser, so switching browsers clears the profile.
        _settings = _settings with { Browser = kind, BrowserProfile = "" };
        SaveSettings();
        FillProfiles();
    }

    void OnProfileChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_backgroundReady || ProfileBox.SelectedItem is not BrowserProfile p || p.Dir == _settings.BrowserProfile) return;
        _settings = _settings with { BrowserProfile = p.Dir };
        SaveSettings();
    }

    async void OnCityChanged(object? sender, RoutedEventArgs e)
    {
        var city = (CityBox.Text ?? "").Trim();
        if (city == "" || city == _settings.City) return;
        _settings = _settings with { City = city };
        SaveSettings();
        await ApplyBackground();
    }

    static Settings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath))!;
        }
        catch (Exception) { }
        return new Settings(Environment.GetEnvironmentVariable("RSS_URL") ?? "http://127.0.0.1:8080",
            Environment.GetEnvironmentVariable("RSS_TOKEN") ?? "");
    }

    void FillServerProfiles(string active)
    {
        var names = _settings.Profiles!.Select(p => p.Name).ToList();
        ServerProfileBox.ItemsSource = names;
        ServerProfileBox.SelectedIndex = Math.Max(0, names.IndexOf(active));
    }

    /// Connects to the profile picked in the box (its saved address and token).
    void OnSwitchProfile(object? sender, RoutedEventArgs e)
    {
        if (_settings.Profiles!.FirstOrDefault(p => p.Name == ServerProfileBox.SelectedItem as string) is not { } p) return;
        _settings = _settings with { ActiveProfile = p.Name };
        UrlBox.Text = p.ServerUrl;
        TokenBox.Text = p.Token;
        OnConnect(null, e);
    }

    /// New profile from the name box and the address/token fields below it; switch to it with 프로필 변경.
    void OnAddProfile(object? sender, RoutedEventArgs e)
    {
        var name = (NewProfileBox.Text ?? "").Trim();
        if (name == "" || _settings.Profiles!.Any(p => p.Name == name))
        {
            Status.Text = name == "" ? "새 프로필 이름을 입력하세요." : $"'{name}' 프로필이 이미 있습니다.";
            return;
        }
        _settings = _settings with { Profiles = [.. _settings.Profiles!, new(name, (UrlBox.Text ?? "").Trim(), (TokenBox.Text ?? "").Trim())] };
        SaveSettings();
        NewProfileBox.Text = "";
        FillServerProfiles(name);
        Status.Text = $"'{name}' 프로필을 만들었습니다. 프로필 변경을 누르면 연결합니다.";
    }

    async void OnConnect(object? sender, RoutedEventArgs e) => await Run(async () =>
    {
        var (url, token) = ((UrlBox.Text ?? "").Trim(), (TokenBox.Text ?? "").Trim());
        // The active profile remembers whatever address/token it last connected with.
        var s = _settings = _settings with
        {
            ServerUrl = url, Token = token,
            Profiles = [.. _settings.Profiles!.Select(p => p.Name == _settings.ActiveProfile ? p with { ServerUrl = url, Token = token } : p)],
        };
        _api = new ApiClient(s.ServerUrl, s.Token);
        Summarizer.Profile = s.ActiveProfile == DefaultProfile ? "" : s.ActiveProfile;
        await LoadFeeds();
        SaveSettings();
        SettingsButton.Flyout?.Hide();
        ServerLabel.Text = s.ActiveProfile + " · " + (Uri.TryCreate(s.ServerUrl, UriKind.Absolute, out var u) ? u.Authority : s.ServerUrl);
        await LoadEntries(reset: true);
    }, "연결했습니다.");
}
