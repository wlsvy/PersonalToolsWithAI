// Current weather (wttr.in) and how each weather scene looks.
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Avalonia.Media;

namespace RssDesktop;

public enum Scene { Clear, Night, Clouds, Rain, Snow, Fog, Storm }

/// Sky gradient, glow color, accent trio and light/dark variant for one scene.
public sealed record SceneLook(string Label, Color Top, Color Bottom, Color Glow, Color Accent, Color AccentSoft, Color AccentInk, bool Dark)
{
    static Color C(uint argb) => Color.FromUInt32(argb);

    public static SceneLook Of(Scene s) => s switch
    {
        Scene.Clear => new("맑음", C(0xFF8EC5FC), C(0xFFFDE6C4), C(0xFFFFF1B8), C(0xFFE8590C), C(0xFFFDECDF), C(0xFFB54208), false),
        Scene.Night => new("밤", C(0xFF0B1026), C(0xFF2B3A67), C(0xFF9FB4FF), C(0xFF8FA8FF), C(0xFF262E4D), C(0xFFC3D0FF), true),
        Scene.Clouds => new("흐림", C(0xFF97A5B8), C(0xFFDCE1E8), C(0xFFFFFFFF), C(0xFF4C6A92), C(0xFFE3E9F2), C(0xFF2F4A6E), false),
        Scene.Rain => new("비", C(0xFF1C2734), C(0xFF3E5468), C(0xFF6C8BA8), C(0xFF5AA9E6), C(0xFF1E3346), C(0xFF9FD0F5), true),
        Scene.Snow => new("눈", C(0xFFD5E1EE), C(0xFFF7FAFC), C(0xFFFFFFFF), C(0xFF3B82C4), C(0xFFE1EEF9), C(0xFF245F96), false),
        Scene.Fog => new("안개", C(0xFFB4B8BE), C(0xFFE6E7E9), C(0xFFFFFFFF), C(0xFF6B7280), C(0xFFECEDEF), C(0xFF4B5260), false),
        _ => new("뇌우", C(0xFF0F1522), C(0xFF2E2A45), C(0xFFA78BFA), C(0xFFA78BFA), C(0xFF2A2440), C(0xFFD4C6FF), true),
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
