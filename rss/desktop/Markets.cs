// Finance dashboard: closes over a chosen range from Yahoo Finance's chart endpoint, drawn as line cards.
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Media;

namespace RssDesktop;

public sealed record Quote(string Name, string Price, string Change, IBrush ChangeBrush, IList<Point> Line, string Range);

public static class Markets
{
    // ponytail: unofficial Yahoo endpoint, no key; if it starts refusing, swap the source here only.
    sealed record Symbol(string Name, string Code, double Scale, string Format);

    static readonly Symbol[] Symbols =
    [
        new("WTI 유가 ($/배럴)", "CL=F", 1, "N2"),
        new("브렌트유 ($/배럴)", "BZ=F", 1, "N2"),
        new("원/달러", "KRW=X", 1, "N2"),
        new("원/100엔", "JPYKRW=X", 100, "N2"),
        new("나스닥", "^IXIC", 1, "N2"),
    ];

    // Indexes match the MarketRange / MarketBar combo boxes in MainWindow.axaml.
    static readonly (string Label, int Days)[] Ranges = [("1주일", 7), ("1개월", 31), ("1년", 366), ("3년", 3 * 366), ("10년", 10 * 366)];
    static readonly (string Code, string Label)[] Bars = [("1d", "일봉"), ("1wk", "주봉"), ("1mo", "월봉")];

    /// The bar actually drawn: 1주일 is too short for weekly bars (always daily); long ranges are coarsened to keep the
    /// line readable at 280px — 3년 at least weekly, 10년 monthly.
    static int EffectiveBar(int range, int bar) => range switch { 0 => 0, 3 => Math.Max(bar, 1), 4 => 2, _ => bar };

    public static string Describe(int range, int bar) =>
        $"{Ranges[range].Label} {Bars[EffectiveBar(range, bar)].Label} 종가, 등락은 직전 봉 대비 (Yahoo Finance)";

    public const double ChartWidth = 280, ChartHeight = 90;
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    // Korean convention: up = red, down = blue.
    static readonly IBrush Up = new SolidColorBrush(Color.Parse("#D13438")), Down = new SolidColorBrush(Color.Parse("#1E6FD9")),
        Flat = new SolidColorBrush(Color.Parse("#6E6E76"));

    static Markets() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");

    /// One card per symbol; a symbol that fails to load shows its error instead of failing the page.
    public static Task<Quote[]> Load(int range, int bar) => Task.WhenAll(Symbols.Select(async s =>
    {
        try { return ToQuote(s, await Closes(s.Code, Ranges[range].Days, Bars[EffectiveBar(range, bar)].Code), Ranges[range].Label); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidDataException)
        {
            return new Quote(s.Name, "—", e.GetBaseException().Message, Flat, [], "");
        }
    }));

    static async Task<double[]> Closes(string code, int days, string interval)
    {
        // period1/period2 instead of range=: Yahoo has no 3y range.
        var now = DateTimeOffset.UtcNow;
        var url = $"https://query1.finance.yahoo.com/v8/finance/chart/{Uri.EscapeDataString(code)}" +
            $"?period1={now.AddDays(-days).ToUnixTimeSeconds()}&period2={now.ToUnixTimeSeconds()}&interval={interval}";
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        var closes = doc.RootElement.GetProperty("chart").GetProperty("result")[0]
            .GetProperty("indicators").GetProperty("quote")[0].GetProperty("close")
            .EnumerateArray().Where(v => v.ValueKind == JsonValueKind.Number).Select(v => v.GetDouble()).ToArray();
        return closes.Length >= 2 ? closes : throw new InvalidDataException("데이터가 부족합니다");
    }

    static Quote ToQuote(Symbol s, double[] closes, string rangeLabel)
    {
        closes = [.. closes.Select(c => c * s.Scale)];
        var (last, prev) = (closes[^1], closes[^2]);
        var diff = last - prev;
        var sign = diff > 0 ? "▲" : diff < 0 ? "▼" : "";
        var change = $"{sign} {Math.Abs(diff).ToString(s.Format, CultureInfo.InvariantCulture)} ({diff / prev:+0.00%;-0.00%;0.00%})".Trim();
        var (min, max) = (closes.Min(), closes.Max());
        var span = max - min == 0 ? 1 : max - min;
        var line = closes.Select((c, i) => new Point(i * ChartWidth / (closes.Length - 1), ChartHeight - (c - min) / span * ChartHeight)).ToList();
        var range = $"{rangeLabel} {min.ToString(s.Format, CultureInfo.InvariantCulture)} ~ {max.ToString(s.Format, CultureInfo.InvariantCulture)}";
        return new Quote(s.Name, last.ToString(s.Format, CultureInfo.InvariantCulture), change, diff > 0 ? Up : diff < 0 ? Down : Flat, line, range);
    }
}
