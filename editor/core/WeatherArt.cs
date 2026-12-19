namespace EditorCore;

public enum WeatherKind { Sunny, Partly, Cloudy, Rain, Snow, Thunder, Fog }
public enum DayPhase { Dawn, Day, Evening, Night }

/// Dashboard weather pixel art and grading, ported from the nvim dashboard (~/.config/nvim/lua/config/weather.lua).
/// Icons are N×N grids of color keys (null = empty): a solid key like "AirGood", or "Name0".."Name15" = a shade of
/// Name from dark (0) to light (15). The host turns keys into colors per theme.
public static class WeatherArt
{
    public const int N = 20;

    public static string Name(WeatherKind k) => k switch
    {
        WeatherKind.Sunny => "맑음", WeatherKind.Partly => "구름 조금", WeatherKind.Cloudy => "흐림", WeatherKind.Rain => "비",
        WeatherKind.Snow => "눈", WeatherKind.Thunder => "뇌우", _ => "안개",
    };

    public static string PhaseName(DayPhase p) => p switch
    {
        DayPhase.Dawn => "새벽", DayPhase.Day => "낮", DayPhase.Evening => "저녁", _ => "밤",
    };

    /// Sunrise-centered dawn [sunrise - 60m, sunrise + 45m), sunset-centered evening [sunset - 45m, sunset + 60m),
    /// daytime in between, and night outside; falls back to fixed clock bands (05–07 / 07–17 / 17–19:30 / night).
    public static DayPhase PhaseAt(TimeSpan now, TimeSpan? sunrise = null, TimeSpan? sunset = null)
    {
        static double Norm(double min) => ((min % 1440) + 1440) % 1440;
        static bool InWindow(double t, double start, double end)
        {
            var (s, e) = (Norm(start), Norm(end));
            return s <= e ? t >= s && t < e : t >= s || t < e;
        }

        var t = Norm(now.TotalMinutes);
        if (sunrise is { } rise && sunset is { } set && rise < set)
        {
            var (r, s) = (rise.TotalMinutes, set.TotalMinutes);
            if (InWindow(t, r - 60, r + 45)) return DayPhase.Dawn;
            if (InWindow(t, s - 45, s + 60)) return DayPhase.Evening;
            if (r + 45 < s - 45 && t >= r + 45 && t < s - 45) return DayPhase.Day;
            return DayPhase.Night;
        }
        return t switch
        {
            >= 5 * 60 and < 7 * 60 => DayPhase.Dawn,
            >= 7 * 60 and < 17 * 60 => DayPhase.Day,
            >= 17 * 60 and < 19 * 60 + 30 => DayPhase.Evening,
            _ => DayPhase.Night,
        };
    }

    /// Solid color key for the kind's label.
    public static string NameKey(WeatherKind k) => k switch
    {
        WeatherKind.Sunny or WeatherKind.Partly => "WeatherSun", WeatherKind.Cloudy => "WeatherCloud", WeatherKind.Rain => "WeatherRain",
        WeatherKind.Snow => "WeatherSnow", WeatherKind.Thunder => "WeatherBolt", _ => "WeatherFog",
    };

    static readonly HashSet<int> WwoSnow = [179, 227, 230, 323, 326, 329, 332, 335, 338, 350, 368, 371, 374, 377];

    /// wttr.in (WWO) code → kind; codes not listed are rain, as in nvim.
    public static WeatherKind FromWwo(int code) => code switch
    {
        113 => WeatherKind.Sunny,
        116 => WeatherKind.Partly,
        119 or 122 => WeatherKind.Cloudy,
        143 or 248 or 260 => WeatherKind.Fog,
        200 or 386 or 389 or 392 or 395 => WeatherKind.Thunder,
        _ when WwoSnow.Contains(code) => WeatherKind.Snow,
        _ => WeatherKind.Rain,
    };

    /// Open-Meteo (WMO) code → kind.
    public static WeatherKind FromWmo(int code) => code switch
    {
        0 => WeatherKind.Sunny,
        <= 2 => WeatherKind.Partly,
        3 => WeatherKind.Cloudy,
        45 or 48 => WeatherKind.Fog,
        >= 95 => WeatherKind.Thunder,
        (>= 71 and <= 77) or 85 or 86 => WeatherKind.Snow,
        _ => WeatherKind.Rain,
    };

    public static string TempKey(double t) =>
        t < 0 ? "WeatherCold" : t < 10 ? "WeatherCool" : t < 20 ? "WeatherMild" : t < 28 ? "WeatherWarm" : "WeatherHot";

    // 환경부 기준 등급
    public static readonly (string Label, string Key)[] Grades = [("좋음", "AirGood"), ("보통", "AirNormal"), ("나쁨", "AirBad"), ("매우나쁨", "AirWorst")];
    static readonly double[] Pm10Limits = [30, 80, 150], Pm25Limits = [15, 35, 75];

    static int GradeIndex(double value, double[] limits)
    {
        for (var i = 0; i < limits.Length; i++)
            if (value <= limits[i]) return i;
        return 3;
    }

    public static int Pm10Grade(double v) => GradeIndex(v, Pm10Limits);
    public static int Pm25Grade(double v) => GradeIndex(v, Pm25Limits);
    /// The worse of the two grades (pm10 on a tie).
    public static (string Label, string Key) WorstGrade(double pm10, double pm25) =>
        Grades[Math.Max(Pm10Grade(pm10), Pm25Grade(pm25))];

    public static readonly IReadOnlyDictionary<string, string> MoonNames = new Dictionary<string, string>
    {
        ["New Moon"] = "삭", ["Waxing Crescent"] = "초승달", ["First Quarter"] = "상현달", ["Waxing Gibbous"] = "차오르는 달",
        ["Full Moon"] = "보름달", ["Waning Gibbous"] = "기우는 달", ["Last Quarter"] = "하현달", ["Waning Crescent"] = "그믐달",
    };

    public static bool IsWaxing(string phase) => phase.Contains("Waxing") || phase == "First Quarter";

    // ---- drawing

    static string?[,] Draw(Func<double, double, string?> pixel)
    {
        var grid = new string?[N, N];
        for (var j = 0; j < N; j++)
            for (var i = 0; i < N; i++)
                grid[j, i] = pixel((i + 0.5) / N * 2 - 1, (j + 0.5) / N * 2 - 1);
        return grid;
    }

    static string Shade(string name, double t) => name + (int)Math.Floor(Math.Clamp(t, 0, 1) * 15 + 0.5);

    static bool InCircle(double x, double y, double cx, double cy, double r) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;

    static bool NearSegment(double x, double y, double ax, double ay, double bx, double by, double w)
    {
        double dx = bx - ax, dy = by - ay;
        var t = Math.Clamp(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0, 1);
        return Math.Pow(x - ax - t * dx, 2) + Math.Pow(y - ay - t * dy, 2) <= w * w;
    }

    static int FloorMod(int a, int b) => ((a % b) + b) % b; // Lua's % on negative numbers

    /// Sun at (cx, cy) scaled by s: bright disc lit from the top left + alternating long and short rays.
    static string? Sun(double x, double y, double cx, double cy, double s)
    {
        double px = (x - cx) / s, py = (y - cy) / s;
        var r = Math.Sqrt(px * px + py * py);
        if (r <= 0.44) return Shade("Sun", 1 - Math.Sqrt(Math.Pow(px + 0.12, 2) + Math.Pow(py + 0.12, 2)) / 0.56 * 0.75);
        var angle = Math.Atan2(py, px);
        var k = (int)Math.Floor(angle / (Math.PI / 4) + 0.5);
        var reach = FloorMod(k, 2) == 0 ? 0.98 : 0.8;
        if (r < 0.58 || r > reach) return null;
        return Math.Abs(r * Math.Sin(angle - k * Math.PI / 4)) < 0.085 ? Shade("Sun", 0.75 - (r - 0.58) * 0.9) : null;
    }

    static bool CloudShape(double x, double y, double dy)
    {
        y -= dy;
        return InCircle(x, y, -0.5, 0.2, 0.3) || InCircle(x, y, -0.05, -0.05, 0.45) || InCircle(x, y, 0.47, 0.13, 0.33)
            || (x > -0.62 && x < 0.62 && y > 0.2 && y < 0.48);
    }

    /// Lit top edge, darker downwards, shaded bottom rim.
    static string? Cloud(double x, double y, double dy, string name = "Cloud")
    {
        if (!CloudShape(x, y, dy)) return null;
        const double step = 2.0 / N;
        var t = 1 - (y - dy + 0.5) / 1.0 * 0.55;
        if (!CloudShape(x, y - step, dy)) t = 1;
        if (!CloudShape(x, y + step, dy)) t -= 0.35;
        return Shade(name, t);
    }

    /// One empty cell around a cloud so the sun behind it keeps a crisp edge.
    static bool CloudGap(double x, double y, double dy)
    {
        const double step = 2.0 / N;
        return CloudShape(x + step, y, dy) || CloudShape(x - step, y, dy) || CloudShape(x, y - step, dy);
    }

    static readonly (double X, double Y)[] Flakes = [(-0.55, 0.45), (0.05, 0.45), (0.55, 0.55), (-0.25, 0.85), (0.35, 0.85)];
    static readonly double[] FogBands = [-0.6, -0.2, 0.2, 0.6];

    static string? WeatherPixel(WeatherKind kind, double x, double y)
    {
        const double step = 2.0 / N;
        switch (kind)
        {
            case WeatherKind.Sunny:
                return Sun(x, y, 0, 0, 1);
            case WeatherKind.Partly:
                return Cloud(x, y, 0.32) ?? (CloudGap(x, y, 0.32) ? null : Sun(x, y, -0.32, -0.36, 0.68));
            case WeatherKind.Cloudy:
            {
                // small dark cloud behind (top right) + big cloud in front (bottom left)
                double fx = (x + 0.1) / 0.9, fy = (y - 0.12) / 0.9;
                if (Cloud(fx, fy, 0) is { } front) return front;
                if (CloudGap(fx, fy, 0)) return null;
                double bx = (x - 0.32) / 0.62, by = (y + 0.42) / 0.62;
                return CloudShape(bx, by, 0) ? Shade("Cloud", CloudShape(bx, by - 0.2, 0) ? 0.3 : 0.5) : null;
            }
            case WeatherKind.Rain:
                if (Cloud(x, y, -0.32, "Storm") is { } rc) return rc;
                // slanted streaks, lighter towards the bottom; Lua % = floor mod
                var m = (x + y * 0.45 + 2) - Math.Floor((x + y * 0.45 + 2) / 0.42) * 0.42;
                return y > 0.3 && y < 0.98 && m < 0.09 ? Shade("Rain", 0.4 + (y - 0.3)) : null;
            case WeatherKind.Snow:
                if (Cloud(x, y, -0.32) is { } sc) return sc;
                foreach (var (px, py) in Flakes)
                {
                    double dx = Math.Abs(x - px), dy = Math.Abs(y - py);
                    if (dx < step / 2 && dy < step / 2) return Shade("Snow", 1);
                    if ((dx < step / 2 && dy < step * 1.5) || (dy < step / 2 && dx < step * 1.5)) return Shade("Snow", 0.6);
                }
                return null;
            case WeatherKind.Thunder:
                if (Cloud(x, y, -0.32, "Storm") is { } tc) return tc;
                return NearSegment(x, y, 0.18, 0.28, -0.1, 0.62, 0.09) || NearSegment(x, y, -0.1, 0.62, 0.18, 0.6, 0.08)
                    || NearSegment(x, y, 0.18, 0.6, -0.08, 0.98, 0.07) ? Shade("Bolt", 1.1 - (y - 0.28)) : null;
            default: // fog: staggered bands, fainter downwards
                for (var k = 1; k <= FogBands.Length; k++)
                {
                    var shift = k % 2 == 0 ? 0.15 : -0.15;
                    var half = 0.8 - Math.Abs(x - shift);
                    if (Math.Abs(y - FogBands[k - 1]) < 0.1 && half > 0) return Shade("Fog", 1 - k * 0.15 - (half < 0.25 ? 0.3 : 0));
                }
                return null;
        }
    }

    public static string?[,] WeatherIcon(WeatherKind kind) => Draw((x, y) => WeatherPixel(kind, x, y));

    /// Cells inside the circle in a fixed shuffled order, so particles land in the same places every time.
    /// The LCG runs in doubles like LuaJIT does (products above 2^53 round), so the layout matches nvim.
    public static readonly (int I, int J)[] DustCells = BuildDustCells();

    static (int, int)[] BuildDustCells()
    {
        var cells = new List<(int, int)>();
        for (var j = 0; j < N; j++)
            for (var i = 0; i < N; i++)
                if (InCircle((i + 0.5) / N * 2 - 1, (j + 0.5) / N * 2 - 1, 0, 0, 0.95)) cells.Add((i, j));
        double seed = 7;
        for (var k = cells.Count; k >= 2; k--)
        {
            seed = seed * 1103515245 + 12345;
            seed -= Math.Floor(seed / 2147483648) * 2147483648;
            var r = (int)(seed - Math.Floor(seed / k) * k); // 0-based (Lua: seed % k + 1)
            (cells[k - 1], cells[r]) = (cells[r], cells[k - 1]);
        }
        return [.. cells];
    }

    /// Big particles (2×2) for PM10, small (1px) for PM2.5; count = concentration, key = grade color.
    /// Particles keep one empty cell around them so they don't merge into blobs.
    public static string?[,] DustIcon(string bigKey, int bigCount, string smallKey, int smallCount)
    {
        var grid = new Dictionary<int, string>(); // keyed y*N+x like the Lua table (edge lookups may wrap rows, as there)
        bool Free(int i, int j, int w)
        {
            for (var y = j - 1; y <= j + w; y++)
                for (var x = i - 1; x <= i + w; x++)
                    if (grid.ContainsKey(y * N + x)) return false;
            return true;
        }
        void Place(int count, int w, string key)
        {
            foreach (var (i, j) in DustCells)
            {
                if (count == 0) return;
                if (i + w > N || j + w > N || !Free(i, j, w)) continue;
                for (var y = j; y < j + w; y++)
                    for (var x = i; x < i + w; x++)
                        grid[y * N + x] = key;
                count--;
            }
        }
        Place(bigCount, 2, bigKey);
        Place(smallCount, 1, smallKey);
        var result = new string?[N, N];
        foreach (var (at, key) in grid) result[at / N, at % N] = key;
        return result;
    }

    /// Dust icon for measured values (counts eyeballed in nvim: max at the 매우나쁨 boundary).
    public static string?[,] DustIcon(double pm10, double pm25) => DustIcon(
        Grades[Pm10Grade(pm10)].Key, Math.Clamp((int)Math.Floor(pm10 / 10 + 0.5), 1, 15),
        Grades[Pm25Grade(pm25)].Key, Math.Clamp((int)Math.Floor(pm25 / 1.8 + 0.5), 2, 42));

    /// Grey particles when there is no air data.
    public static string?[,] DustIconUnknown() => DustIcon("WeatherFog", 3, "WeatherFog", 6);

    // Full moon photo (pixabay) shrunk to 20×20: 0..f = brightness, '.' = outside the disc.
    static readonly string[] MoonMap =
    [
        ".......489874.......",
        ".....8bccaa9aa6.....",
        "...0ba9889888aa92...",
        "..077a977aaa899aa2..",
        "..5697456898779bba..",
        ".44575455786557ba75.",
        ".456555568855558a96.",
        "25585556679666445a94",
        "64566677876576444777",
        "944577ab9688a9557658",
        "b5459798667acba7b86a",
        "a844667879abccdaab89",
        "6945457798bbccdd8a96",
        ".b85556677abcccdbbd.",
        ".ab9986866accdcdcdd.",
        "..dcb56876aeeddccd..",
        "..5dd999bcffedddd6..",
        "...6cbbccefffddd6...",
        ".....abcceffedc.....",
        ".......8de654.......",
    ];

    /// Lit side "L", shadow side "S". Waxing moons are lit on the right, waning on the left (northern hemisphere).
    public static string?[,] MoonIcon(double illumination, bool waxing) => Draw((x, y) =>
    {
        int i = (int)Math.Floor((x + 1) / 2 * N), j = (int)Math.Floor((y + 1) / 2 * N);
        var ch = MoonMap[j][i];
        if (ch == '.') return null;
        var terminator = (1 - 2 * illumination) * Math.Sqrt(Math.Max(0, 1 - y * y));
        var lit = waxing ? x > terminator : x < -terminator;
        // edge samples are mixed with the photo's background, so brightness has a floor of 3
        return (lit ? "L" : "S") + Math.Max(3, Convert.ToInt32(ch.ToString(), 16));
    });
}
