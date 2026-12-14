using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace EditorDesktop;

/// Colors for EditorCore.WeatherArt keys, light/dark as in the nvim dashboard (catppuccin latte / mocha).
static class WeatherPalette
{
    static readonly Dictionary<string, string> DarkSolid = new()
    {
        ["WeatherSun"] = "#f9e2af", ["WeatherCloud"] = "#cdd6f4", ["WeatherRain"] = "#89b4fa", ["WeatherSnow"] = "#ffffff",
        ["WeatherBolt"] = "#fab387", ["WeatherFog"] = "#9399b2", ["WeatherCold"] = "#74c7ec", ["WeatherCool"] = "#94e2d5",
        ["WeatherMild"] = "#a6e3a1", ["WeatherWarm"] = "#f9e2af", ["WeatherHot"] = "#f38ba8",
        ["AirGood"] = "#89b4fa", ["AirNormal"] = "#a6e3a1", ["AirBad"] = "#fab387", ["AirWorst"] = "#f38ba8", ["WeatherMoon"] = "#f9e2af",
    };

    static readonly Dictionary<string, string> LightSolid = new()
    {
        ["WeatherSun"] = "#df8e1d", ["WeatherCloud"] = "#7c7f93", ["WeatherRain"] = "#1e66f5", ["WeatherSnow"] = "#04a5e5",
        ["WeatherBolt"] = "#fe640b", ["WeatherFog"] = "#9ca0b0", ["WeatherCold"] = "#1e66f5", ["WeatherCool"] = "#179299",
        ["WeatherMild"] = "#40a02b", ["WeatherWarm"] = "#df8e1d", ["WeatherHot"] = "#d20f39",
        ["AirGood"] = "#1e66f5", ["AirNormal"] = "#40a02b", ["AirBad"] = "#fe640b", ["AirWorst"] = "#d20f39", ["WeatherMoon"] = "#df8e1d",
    };

    // Shade ends {dark end, light end}; L / S = lit / shadow side of the moon, Storm = dark rain cloud.
    static readonly Dictionary<string, (string, string)> DarkShades = new()
    {
        ["Sun"] = ("#e0702a", "#fff6c2"), ["Cloud"] = ("#6c7086", "#f5f7ff"), ["Storm"] = ("#45475a", "#a6adc8"),
        ["Rain"] = ("#2f5fc4", "#b4d0ff"), ["Snow"] = ("#8fa4c8", "#ffffff"), ["Bolt"] = ("#e08a00", "#fff27a"),
        ["Fog"] = ("#45475a", "#bac2de"), ["L"] = ("#6e5c2e", "#fff4c8"), ["S"] = ("#232434", "#3a3c4e"),
    };

    static readonly Dictionary<string, (string, string)> LightShades = new()
    {
        ["Sun"] = ("#b8460c", "#f7c548"), ["Cloud"] = ("#5c5f77", "#b4b8c8"), ["Storm"] = ("#3c3f52", "#8c8fa1"),
        ["Rain"] = ("#0b3fb5", "#5b93f7"), ["Snow"] = ("#04729a", "#58c4ec"), ["Bolt"] = ("#c24a00", "#f59e0b"),
        ["Fog"] = ("#7c7f93", "#c5c9d4"), ["L"] = ("#8a5a12", "#f2b544"), ["S"] = ("#c5c9d4", "#e0e3ea"),
    };

    public static Color Resolve(string key, bool dark)
    {
        if ((dark ? DarkSolid : LightSolid).TryGetValue(key, out var solid)) return Color.Parse(solid);
        var split = key.IndexOfAny("0123456789".ToCharArray());
        var (a, b) = (dark ? DarkShades : LightShades)[key[..split]];
        var t = int.Parse(key[split..]) / 15.0;
        Color ca = Color.Parse(a), cb = Color.Parse(b);
        byte L(byte x, byte y) => (byte)Math.Floor(x + (y - x) * t + 0.5);
        return Color.FromRgb(L(ca.R, cb.R), L(ca.G, cb.G), L(ca.B, cb.B));
    }

    public static IBrush Brush(string key, bool dark) => new SolidColorBrush(Resolve(key, dark));
}

/// A WeatherArt grid drawn as square pixels (whole-pixel cells, so no seams between them).
sealed class PixelIcon(string?[,] keys, bool dark, int cell = 8) : Control
{
    readonly Dictionary<string, IBrush> _brushes = [];

    protected override Size MeasureOverride(Size availableSize) => new(keys.GetLength(1) * cell, keys.GetLength(0) * cell);

    public override void Render(DrawingContext context)
    {
        for (var j = 0; j < keys.GetLength(0); j++)
            for (var i = 0; i < keys.GetLength(1); i++)
                if (keys[j, i] is { } key)
                {
                    if (!_brushes.TryGetValue(key, out var brush)) _brushes[key] = brush = WeatherPalette.Brush(key, dark);
                    context.FillRectangle(brush, new Rect(i * cell, j * cell, cell, cell));
                }
    }
}
