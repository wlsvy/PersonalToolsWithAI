// Server settings from the environment.
// Keys and defaults are documented in rss/docs/config.ai.md; keep both in sync.
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;

namespace RssServer;

public sealed class ConfigException(string message) : Exception(message);

public sealed record Config
{
    public static readonly string Version =
        typeof(Config).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "dev";

    public required string Addr { get; init; }
    public required string DbPath { get; init; }
    public required string Token { get; init; }
    public required TimeSpan Interval { get; init; }
    public required TimeSpan FetchTimeout { get; init; }
    public required int FetchConcurrency { get; init; }
    public required long MaxFeedBytes { get; init; }
    public required long MaxOpmlBytes { get; init; }
    public required long MaxJsonBytes { get; init; }
    public required int PageDefault { get; init; }
    public required int PageMax { get; init; }
    public required string UserAgent { get; init; }
    public required string WebDir { get; init; }
    public required TimeSpan ReadHeaderTimeout { get; init; }
    public required TimeSpan ShutdownTimeout { get; init; }
    public required bool AllowPrivateFetch { get; init; }
    public required string SyncDir { get; init; }
    /// Named profile ("" = default): its own DB file and sync folder, so several subscription sets can coexist.
    public required string Profile { get; init; }
    public required TimeSpan SyncInterval { get; init; }
    public required string SyncMachine { get; init; }
    public required TimeSpan SyncReadTtl { get; init; }
    public required TimeSpan SyncDeleteTtl { get; init; }

    /// Reads config through getenv (Environment.GetEnvironmentVariable in production) and validates it.
    public static Config Load(Func<string, string?> getenv)
    {
        var errs = new List<string>();

        string Str(string key, string def) => getenv(key) is { Length: > 0 } v ? v : def;

        TimeSpan Dur(string key, TimeSpan def)
        {
            var v = getenv(key);
            if (string.IsNullOrEmpty(v)) return def;
            if (TryParseDuration(v, out var d) && d > TimeSpan.Zero) return d;
            errs.Add($"{key}: invalid duration \"{v}\"");
            return def;
        }

        long Num(string key, long def)
        {
            var v = getenv(key);
            if (string.IsNullOrEmpty(v)) return def;
            if (long.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) && n > 0) return n;
            errs.Add($"{key}: invalid positive integer \"{v}\"");
            return def;
        }

        bool Flag(string key, bool def)
        {
            var v = getenv(key);
            if (string.IsNullOrEmpty(v)) return def;
            switch (v)
            {
                case "1" or "t" or "T" or "true" or "TRUE" or "True": return true;
                case "0" or "f" or "F" or "false" or "FALSE" or "False": return false;
            }
            errs.Add($"{key}: invalid boolean \"{v}\"");
            return def;
        }

        var profile = Str("RSS_PROFILE", "");
        if (profile != "" && !ProfileName.IsMatch(profile)) errs.Add($"RSS_PROFILE: use lowercase letters, digits, - or _ (\"{profile}\")");
        var c = new Config
        {
            Addr = Str("RSS_ADDR", "127.0.0.1:8080"),
            DbPath = Str("RSS_DB", profile == "" ? "./rss.db" : $"./rss-{profile}.db"),
            Token = Str("RSS_TOKEN", ""),
            Interval = Dur("RSS_INTERVAL", TimeSpan.FromMinutes(30)),
            FetchTimeout = Dur("RSS_FETCH_TIMEOUT", TimeSpan.FromSeconds(20)),
            FetchConcurrency = (int)Num("RSS_FETCH_CONCURRENCY", 4),
            MaxFeedBytes = Num("RSS_MAX_FEED_BYTES", 10 << 20),
            MaxOpmlBytes = Num("RSS_MAX_OPML_BYTES", 2 << 20),
            MaxJsonBytes = Num("RSS_MAX_JSON_BYTES", 64 << 10),
            PageDefault = (int)Num("RSS_PAGE_DEFAULT", 50),
            PageMax = (int)Num("RSS_PAGE_MAX", 200),
            UserAgent = Str("RSS_USER_AGENT", "rss-server/" + Version),
            WebDir = Str("RSS_WEB_DIR", ""),
            ReadHeaderTimeout = Dur("RSS_READ_HEADER_TIMEOUT", TimeSpan.FromSeconds(10)),
            ShutdownTimeout = Dur("RSS_SHUTDOWN_TIMEOUT", TimeSpan.FromSeconds(10)),
            AllowPrivateFetch = Flag("RSS_ALLOW_PRIVATE_FETCH", false),
            SyncDir = Str("RSS_SYNC_DIR", ""),
            Profile = profile,
            SyncInterval = Dur("RSS_SYNC_INTERVAL", TimeSpan.FromMinutes(10)),
            SyncMachine = Str("RSS_SYNC_MACHINE", Environment.MachineName),
            SyncReadTtl = Dur("RSS_SYNC_READ_TTL", TimeSpan.FromHours(6)),
            SyncDeleteTtl = Dur("RSS_SYNC_DELETE_TTL", TimeSpan.FromDays(30)),
        };
        if (c.Token == "") errs.Add("RSS_TOKEN is required");
        if (c.SyncDir != "" && !Directory.Exists(c.SyncDir)) errs.Add($"RSS_SYNC_DIR: directory not found \"{c.SyncDir}\"");
        if (c.PageDefault > c.PageMax) errs.Add("RSS_PAGE_DEFAULT must not exceed RSS_PAGE_MAX");
        if (errs.Count > 0) throw new ConfigException(string.Join(Environment.NewLine, errs));
        return c;
    }

    static readonly Regex ProfileName = new("^[a-z0-9_-]+$", RegexOptions.CultureInvariant);

    static readonly Regex DurationPart = new(@"\G(\d+(?:\.\d*)?|\.\d+)(ns|us|µs|ms|s|m|h)", RegexOptions.CultureInvariant);

    /// Parses Go-style durations ("30m", "1h30m", "1.5s", "500ms") so existing env files keep working.
    public static bool TryParseDuration(string s, out TimeSpan d)
    {
        d = TimeSpan.Zero;
        if (s == "0") return true;
        var pos = 0;
        double ticks = 0;
        while (pos < s.Length)
        {
            var m = DurationPart.Match(s, pos);
            if (!m.Success) return false;
            var unit = m.Groups[2].Value switch
            {
                "ns" => TimeSpan.TicksPerMicrosecond / 1000.0,
                "us" or "µs" => TimeSpan.TicksPerMicrosecond,
                "ms" => TimeSpan.TicksPerMillisecond,
                "s" => TimeSpan.TicksPerSecond,
                "m" => TimeSpan.TicksPerMinute,
                _ => TimeSpan.TicksPerHour,
            };
            ticks += double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * unit;
            pos += m.Length;
        }
        if (pos == 0 || ticks > TimeSpan.MaxValue.Ticks) return false;
        d = TimeSpan.FromTicks((long)ticks);
        return true;
    }
}
