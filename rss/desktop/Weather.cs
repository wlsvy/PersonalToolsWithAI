// Current weather (wttr.in) and how each weather scene looks.
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Avalonia.Media;

namespace RssDesktop;

public enum Scene { Clear, Night, Clouds, Rain, Snow, Fog, Storm }

/// Sky gradient, glow color, accent trio and light/dark variant for one scene.
public sealed record SceneLook(string Label, string Icon, Color Top, Color Bottom, Color Glow, Color Accent, Color AccentSoft, Color AccentInk, bool Dark)
{
    static Color C(uint argb) => Color.FromUInt32(argb);

    public static SceneLook Of(Scene s) => s switch
    {
        Scene.Clear => new("맑음", "☀", C(0xFF8EC5FC), C(0xFFFDE6C4), C(0xFFFFF1B8), C(0xFFE8590C), C(0xFFFDECDF), C(0xFFB54208), false),
        // Twilight rather than pitch black, so it stays a light theme.
        Scene.Night => new("밤", "☾", C(0xFF27325E), C(0xFFB9AEDB), C(0xFFFFF4D6), C(0xFF5B5BD6), C(0xFFE7E6FB), C(0xFF3E3AA8), false),
        Scene.Clouds => new("흐림", "☁", C(0xFF97A5B8), C(0xFFDCE1E8), C(0xFFFFFFFF), C(0xFF4C6A92), C(0xFFE3E9F2), C(0xFF2F4A6E), false),
        // Overcast slate-blue, still a light theme.
        Scene.Rain => new("비", "☂", C(0xFF6F879E), C(0xFFD3DDE7), C(0xFFFFFFFF), C(0xFF2F78B7), C(0xFFDCEAF6), C(0xFF1F5A8C), false),
        // Darker, cooler sky than before so white flakes and the snow drift actually show.
        Scene.Snow => new("눈", "❄", C(0xFF7F97B2), C(0xFFDDE6EF), C(0xFFFFFFFF), C(0xFF3B82C4), C(0xFFE1EEF9), C(0xFF245F96), false),
        Scene.Fog => new("안개", "≋", C(0xFF8E9A9C), C(0xFFCDD3D2), C(0xFFFFFFFF), C(0xFF5F6B6D), C(0xFFE8ECEB), C(0xFF3F4A4C), false),
        _ => new("뇌우", "⚡", C(0xFF625E82), C(0xFFD3CEE3), C(0xFFFFFFFF), C(0xFF6D4FD1), C(0xFFE9E3FA), C(0xFF4B33A3), false),
    };
}

public sealed record WeatherNow(string Place, Scene Scene, double Temperature);

/// Current weather from wttr.in (JSON format j1, no API key).
public static class WeatherService
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public static async Task<WeatherNow> Fetch(string city)
    {
        var d = await Http.GetFromJsonAsync<JsonElement>($"https://wttr.in/{Uri.EscapeDataString(city)}?format=j1");
        var cur = d.GetProperty("current_condition")[0];
        var astro = d.GetProperty("weather")[0].GetProperty("astronomy")[0];
        var inv = CultureInfo.InvariantCulture;
        // ponytail: compares sunrise/sunset (city-local) with this PC's clock; fine while both are in the same time zone.
        var now = DateTime.Now.TimeOfDay;
        var day = DateTime.TryParse(astro.GetProperty("sunrise").GetString(), inv, DateTimeStyles.None, out var rise) &&
                  DateTime.TryParse(astro.GetProperty("sunset").GetString(), inv, DateTimeStyles.None, out var set)
            ? now >= rise.TimeOfDay && now < set.TimeOfDay
            : now.Hours is >= 7 and < 18;
        return new WeatherNow(city, Map(int.Parse(cur.GetProperty("weatherCode").GetString()!, inv), day),
            double.Parse(cur.GetProperty("temp_C").GetString()!, inv));
    }

    /// WWO weather code (used by wttr.in) → scene.
    public static Scene Map(int code, bool day) => code switch
    {
        200 or 386 or 389 or 392 or 395 => Scene.Storm,
        179 or 182 or 185 or 227 or 230 or (>= 317 and <= 338) or 350 or (>= 362 and <= 377) => Scene.Snow,
        176 or 263 or 266 or 281 or 284 or (>= 293 and <= 314) or (>= 353 and <= 359) => Scene.Rain,
        143 or 248 or 260 => Scene.Fog,
        119 or 122 => day ? Scene.Clouds : Scene.Night,
        _ => day ? Scene.Clear : Scene.Night,
    };
}
