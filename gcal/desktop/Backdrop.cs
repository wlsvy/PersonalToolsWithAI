using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;

using GcalDesktop;

// Linked into rss/desk too (DESK defined there): same partial MainWindow, that app's namespace.
#if DESK
namespace RssDesktop;
#else
namespace GcalDesktop;
#endif

/// User overrides of the backdrop for one theme variant. Colors are #AARRGGBB (AA = strength); radius and the glow's
/// origin (X, Y) are % of the window. Origin defaults match files saved before X/Y existed (cool top-left, warm bottom-right).
public sealed record BackdropLook(string Base, string Cool, double CoolRadius, string Warm, double WarmRadius,
    double CoolX = 0, double CoolY = 0, double WarmX = 100, double WarmY = 100);

/// Backdrop tuning card (sample host only; rss/desktop has its own weather backdrop). Defaults stay in MainWindow.axaml's
/// ThemeDictionaries; a saved look is set on the window's own Resources, which win over the theme dictionaries.
partial class MainWindow
{
    static readonly string BackdropPath = Path.Combine(GoogleApi.Dir, "backdrop.json");
    Dictionary<string, BackdropLook> _looks = LoadLooks(); // key: "Light" / "Dark"
    bool _filling; // true while the card is being filled from the current look, so its change events don't write back

    string Variant => ActualThemeVariant == ThemeVariant.Dark ? "Dark" : "Light";

    void InitBackdrop()
    {
        BackdropCard.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && BackdropCard.IsVisible) FillCard(); };
        foreach (var picker in new[] { BaseColor, CoolColor, WarmColor }) picker.ColorChanged += (_, _) => OnBackdropChanged();
        foreach (var slider in new[] { CoolRadius, WarmRadius, CoolX, CoolY, WarmX, WarmY }) slider.ValueChanged += (_, _) => OnBackdropChanged();
        ActualThemeVariantChanged += (_, _) => ApplyLook();
        ApplyLook();
        Closing += (_, _) => SaveLooks();
    }

    /// Saved look for the current theme → window resources; none → remove the overrides so the XAML defaults show.
    void ApplyLook()
    {
        foreach (var key in new[] { "BackdropBase", "GlowCool", "GlowWarm" }) Resources.Remove(key);
        if (!_looks.TryGetValue(Variant, out var look)) { FillCard(); return; }
        Resources["BackdropBase"] = new SolidColorBrush(Color.Parse(look.Base));
        Resources["GlowCool"] = Glow(Color.Parse(look.Cool), new RelativePoint(look.CoolX / 100, look.CoolY / 100, RelativeUnit.Relative), look.CoolRadius);
        Resources["GlowWarm"] = Glow(Color.Parse(look.Warm), new RelativePoint(look.WarmX / 100, look.WarmY / 100, RelativeUnit.Relative), look.WarmRadius);
        FillCard();
    }

    static RadialGradientBrush Glow(Color color, RelativePoint corner, double radius) => new()
    {
        Center = corner,
        GradientOrigin = corner,
        RadiusX = new RelativeScalar(radius / 100, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(radius * 1.2 / 100, RelativeUnit.Relative),
        GradientStops = { new GradientStop(color, 0), new GradientStop(Colors.Transparent, 1) },
    };

    /// Card controls ← the look in effect (saved or XAML default).
    void FillCard()
    {
        _filling = true;
        BaseColor.Color = FirstStop("BackdropBase");
        CoolColor.Color = FirstStop("GlowCool");
        WarmColor.Color = FirstStop("GlowWarm");
        CoolRadius.Value = Radius("GlowCool");
        WarmRadius.Value = Radius("GlowWarm");
        (CoolX.Value, CoolY.Value) = Origin("GlowCool");
        (WarmX.Value, WarmY.Value) = Origin("GlowWarm");
        _filling = false;
    }

    Color FirstStop(string key) => this.TryFindResource(key, ActualThemeVariant, out var v) switch
    {
        true when v is GradientBrush g && g.GradientStops.Count > 0 => g.GradientStops[0].Color,
        true when v is ISolidColorBrush s => s.Color,
        _ => Colors.Transparent,
    };

    double Radius(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is RadialGradientBrush r ? r.RadiusX.Scalar * 100 : 70;

    (double X, double Y) Origin(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is RadialGradientBrush r
            ? (r.GradientOrigin.Point.X * 100, r.GradientOrigin.Point.Y * 100)
            : (0, 0);

    /// Any card control changed → save as this theme's look and apply at once.
    void OnBackdropChanged()
    {
        if (_filling) return;
        _looks[Variant] = new BackdropLook(BaseColor.Color.ToString(), CoolColor.Color.ToString(), CoolRadius.Value,
            WarmColor.Color.ToString(), WarmRadius.Value, CoolX.Value, CoolY.Value, WarmX.Value, WarmY.Value);
        ApplyLook();
    }

    void OnBackdropReset(object? sender, RoutedEventArgs e)
    {
        _looks.Remove(Variant);
        ApplyLook();
        SaveLooks();
    }

    void OnBackdropClose(object? sender, RoutedEventArgs e)
    {
        BackdropCard.IsVisible = false;
        SaveLooks();
    }

    static Dictionary<string, BackdropLook> LoadLooks()
    {
        try
        {
            if (File.Exists(BackdropPath)) return JsonSerializer.Deserialize<Dictionary<string, BackdropLook>>(File.ReadAllText(BackdropPath)) ?? [];
        }
        catch (JsonException) { } // broken file → defaults; the next save overwrites it
        return [];
    }

    void SaveLooks()
    {
        Directory.CreateDirectory(GoogleApi.Dir);
        File.WriteAllText(BackdropPath, JsonSerializer.Serialize(_looks, new JsonSerializerOptions { WriteIndented = true }));
    }
}
