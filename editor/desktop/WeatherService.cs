using System.Globalization;
using System.Text.Json;
using EditorCore;

namespace EditorDesktop;

public sealed record WeatherPlace(string Name, double Lat, double Lon);

/// Main place from wttr.in (moon phase, feels-like); moon phase strings are wttr.in's English names.
/// Sunrise / Sunset are local times of day from wttr.in's astronomy block (null if unparseable), used to pick Dawn / Day / Evening / Night.
public sealed record MainWeather(int WwoCode, double Temp, double FeelsLike, int Humidity, int WindKmph, string MoonPhase, double MoonIllumination, TimeSpan? Sunrise, TimeSpan? Sunset);
public sealed record PlaceWeather(int WmoCode, double Temp);
public sealed record AirQuality(double Pm10, double Pm25);

/// Main = places[0]; Air[i] = places[i]; Others[i] = places[i + 1]. Any part that failed is null.
public sealed record WeatherReport(MainWeather? Main, AirQuality?[] Air, PlaceWeather?[] Others);

/// Dashboard weather, same sources as the nvim dashboard: wttr.in for the main place, Open-Meteo for the other places and
/// air quality (several places in one request). No API keys.
public static class WeatherService
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static readonly WeatherPlace[] DefaultPlaces =
    [
        new("서울", 37.5665, 126.9780),
        new("서울 광진", 37.5385, 127.0823),
        new("서울 강남", 37.5172, 127.0473),
        new("제주 제주시", 33.4996, 126.5312),
    ];

    public static async Task<WeatherReport> Fetch(IReadOnlyList<WeatherPlace> places)
    {
        var others = places.Skip(1).ToList();
        var main = Try(async () => ParseMain(await Get($"https://wttr.in/{F(places[0].Lat)},{F(places[0].Lon)}?format=j2")));
        var air = Try(async () => List(await Get($"https://air-quality-api.open-meteo.com/v1/air-quality?{Coords(places)}&current=pm10,pm2_5"))
            .Select(e => (AirQuality?)new AirQuality(Num(e, "pm10"), Num(e, "pm2_5"))).ToArray());
        var rest = others.Count == 0 ? Task.FromResult<PlaceWeather?[]?>([])
            : Try(async () => List(await Get($"https://api.open-meteo.com/v1/forecast?{Coords(others)}&current=temperature_2m,weather_code"))
                .Select(e => (PlaceWeather?)new PlaceWeather((int)Num(e, "weather_code"), Num(e, "temperature_2m"))).ToArray());
        await Task.WhenAll(main, air, rest);
        return new WeatherReport(main.Result, Pad(air.Result, places.Count), Pad(rest.Result, others.Count));
    }

    static async Task<T?> Try<T>(Func<Task<T>> get) where T : class
    {
        try { return await get(); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException
                                      or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    static async Task<JsonElement> Get(string url) => JsonDocument.Parse(await Http.GetStringAsync(url)).RootElement;

    static string F(double v) => v.ToString(Inv); // never "37,5" on a comma-decimal locale

    static string Coords(IEnumerable<WeatherPlace> places) =>
        $"latitude={string.Join(',', places.Select(p => F(p.Lat)))}&longitude={string.Join(',', places.Select(p => F(p.Lon)))}";

    /// Open-Meteo answers one place with an object and several with an array.
    static IEnumerable<JsonElement> List(JsonElement root) => root.ValueKind == JsonValueKind.Array ? root.EnumerateArray() : [root];

    static double Num(JsonElement place, string name) => place.GetProperty("current").GetProperty(name).GetDouble();

    static T?[] Pad<T>(T?[]? items, int count) where T : class =>
        Enumerable.Range(0, count).Select(i => items != null && i < items.Length ? items[i] : null).ToArray();

    static MainWeather ParseMain(JsonElement d)
    {
        var cur = d.GetProperty("current_condition")[0];
        var astro = d.GetProperty("weather")[0].GetProperty("astronomy")[0];
        string S(JsonElement e, string name) => e.GetProperty(name).GetString()!;
        // shortcut: compares the place's sunrise/sunset ("07:39 AM") with this PC's clock; wrong if the place is in another time zone.
        TimeSpan? rise = DateTime.TryParse(S(astro, "sunrise"), Inv, DateTimeStyles.None, out var r) ? r.TimeOfDay : null;
        TimeSpan? set = DateTime.TryParse(S(astro, "sunset"), Inv, DateTimeStyles.None, out var s) ? s.TimeOfDay : null;
        return new MainWeather(int.Parse(S(cur, "weatherCode"), Inv), double.Parse(S(cur, "temp_C"), Inv), double.Parse(S(cur, "FeelsLikeC"), Inv),
            int.Parse(S(cur, "humidity"), Inv), int.Parse(S(cur, "windspeedKmph"), Inv), S(astro, "moon_phase"), double.Parse(S(astro, "moon_illumination"), Inv), rise, set);
    }

    /// Current Dawn / Day / Evening / Night from wttr.in sunrise & sunset when available, otherwise by local clock.
    public static DayPhase CurrentPhase(MainWeather? main = null) =>
        WeatherArt.PhaseAt(DateTime.Now.TimeOfDay, main?.Sunrise, main?.Sunset);
}
