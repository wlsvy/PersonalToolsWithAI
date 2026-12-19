using EditorCore;

public class WeatherArtTests
{
    const int N = WeatherArt.N;

    static IEnumerable<string> Keys(string?[,] grid) => grid.Cast<string?>().OfType<string>();

    [Theory]
    [InlineData(113, WeatherKind.Sunny)]
    [InlineData(116, WeatherKind.Partly)]
    [InlineData(122, WeatherKind.Cloudy)]
    [InlineData(248, WeatherKind.Fog)]
    [InlineData(389, WeatherKind.Thunder)]
    [InlineData(338, WeatherKind.Snow)]
    [InlineData(296, WeatherKind.Rain)]
    [InlineData(999, WeatherKind.Rain)]
    public void Wwo(int code, WeatherKind kind) => Assert.Equal(kind, WeatherArt.FromWwo(code));

    [Theory]
    [InlineData(0, WeatherKind.Sunny)]
    [InlineData(2, WeatherKind.Partly)]
    [InlineData(3, WeatherKind.Cloudy)]
    [InlineData(48, WeatherKind.Fog)]
    [InlineData(61, WeatherKind.Rain)]
    [InlineData(75, WeatherKind.Snow)]
    [InlineData(86, WeatherKind.Snow)]
    [InlineData(96, WeatherKind.Thunder)]
    public void Wmo(int code, WeatherKind kind) => Assert.Equal(kind, WeatherArt.FromWmo(code));

    [Fact]
    public void GradeBoundariesAreInclusive()
    {
        Assert.Equal([0, 0, 1, 1, 2, 2, 3], new double[] { 0, 30, 31, 80, 81, 150, 151 }.Select(WeatherArt.Pm10Grade));
        Assert.Equal([0, 0, 1, 1, 2, 2, 3], new double[] { 0, 15, 16, 35, 36, 75, 76 }.Select(WeatherArt.Pm25Grade));
        Assert.Equal("나쁨", WeatherArt.WorstGrade(9, 40).Label);
    }

    [Fact]
    public void EveryIconDrawsSomething()
    {
        foreach (var kind in Enum.GetValues<WeatherKind>())
            Assert.True(Keys(WeatherArt.WeatherIcon(kind)).Count() > 20, kind.ToString());
    }

    [Fact]
    public void ShadesStayInRange()
    {
        var all = Enum.GetValues<WeatherKind>().SelectMany(k => Keys(WeatherArt.WeatherIcon(k)))
            .Concat(Keys(WeatherArt.MoonIcon(0.3, true)));
        foreach (var key in all)
        {
            var level = int.Parse(new string(key.SkipWhile(char.IsLetter).ToArray()));
            Assert.InRange(level, 0, 15);
        }
    }

    [Fact]
    public void DustCellsAreAShuffleOfTheCircle()
    {
        var cells = WeatherArt.DustCells;
        Assert.Equal(cells.Length, cells.Distinct().Count());
        Assert.All(cells, c => Assert.True(c.I is >= 0 and < N && c.J is >= 0 and < N));
        Assert.NotEqual(cells.OrderBy(c => c.J).ThenBy(c => c.I), cells); // shuffled
    }

    [Fact]
    public void DustCountsAndSpacing()
    {
        var grid = WeatherArt.DustIcon("Big", 5, "Small", 7);
        Assert.Equal(5 * 4, Keys(grid).Count(k => k == "Big"));
        Assert.Equal(7, Keys(grid).Count(k => k == "Small"));
        Assert.Equal(grid, WeatherArt.DustIcon("Big", 5, "Small", 7)); // deterministic
        // A small particle never touches anything (8-neighbourhood).
        for (var j = 0; j < N; j++)
            for (var i = 0; i < N; i++)
            {
                if (grid[j, i] != "Small") continue;
                for (var y = Math.Max(0, j - 1); y <= Math.Min(N - 1, j + 1); y++)
                    for (var x = Math.Max(0, i - 1); x <= Math.Min(N - 1, i + 1); x++)
                        if ((x, y) != (i, j)) Assert.Null(grid[y, x]);
            }
    }

    [Fact]
    public void DustCountsAreClamped()
    {
        Assert.Equal(1 * 4 + 2, Keys(WeatherArt.DustIcon(0, 0)).Count(k => k == "AirGood")); // 1 big + 2 small, all 좋음
        Assert.Equal(15 * 4, Keys(WeatherArt.DustIcon(900, 0)).Count(k => k == "AirWorst"));
    }

    [Fact]
    public void WaxingCrescentIsLitOnTheRight()
    {
        var moon = WeatherArt.MoonIcon(0.2, waxing: true);
        Assert.StartsWith("L", moon[N / 2, N - 2]);
        Assert.StartsWith("S", moon[N / 2, 1]);
        var waning = WeatherArt.MoonIcon(0.2, waxing: false);
        Assert.StartsWith("L", waning[N / 2, 1]);
        Assert.Null(moon[0, 0]);
    }

    [Fact]
    public void MoonPhaseNames()
    {
        Assert.True(WeatherArt.IsWaxing("First Quarter"));
        Assert.False(WeatherArt.IsWaxing("Last Quarter"));
        Assert.Equal("초승달", WeatherArt.MoonNames["Waxing Crescent"]);
    }

    [Fact]
    public void DayPhasesFollowSunriseAndSunset()
    {
        var rise = new TimeSpan(7, 30, 0);
        var set = new TimeSpan(17, 20, 0);
        Assert.Equal(DayPhase.Night, WeatherArt.PhaseAt(new TimeSpan(6, 29, 0), rise, set));
        Assert.Equal(DayPhase.Dawn, WeatherArt.PhaseAt(new TimeSpan(6, 30, 0), rise, set));
        Assert.Equal(DayPhase.Dawn, WeatherArt.PhaseAt(new TimeSpan(8, 14, 0), rise, set));
        Assert.Equal(DayPhase.Day, WeatherArt.PhaseAt(new TimeSpan(8, 15, 0), rise, set));
        Assert.Equal(DayPhase.Day, WeatherArt.PhaseAt(new TimeSpan(16, 34, 0), rise, set));
        Assert.Equal(DayPhase.Evening, WeatherArt.PhaseAt(new TimeSpan(16, 35, 0), rise, set));
        Assert.Equal(DayPhase.Evening, WeatherArt.PhaseAt(new TimeSpan(18, 19, 0), rise, set));
        Assert.Equal(DayPhase.Night, WeatherArt.PhaseAt(new TimeSpan(18, 20, 0), rise, set));
        Assert.Equal(DayPhase.Night, WeatherArt.PhaseAt(new TimeSpan(23, 45, 0), rise, set));
    }

    [Fact]
    public void DayPhasesFallBackToClockWhenAstronomyIsMissing()
    {
        Assert.Equal(DayPhase.Night, WeatherArt.PhaseAt(new TimeSpan(4, 59, 0)));
        Assert.Equal(DayPhase.Dawn, WeatherArt.PhaseAt(new TimeSpan(5, 30, 0)));
        Assert.Equal(DayPhase.Day, WeatherArt.PhaseAt(new TimeSpan(12, 0, 0)));
        Assert.Equal(DayPhase.Evening, WeatherArt.PhaseAt(new TimeSpan(18, 0, 0)));
        Assert.Equal(DayPhase.Night, WeatherArt.PhaseAt(new TimeSpan(20, 0, 0)));
    }
}
