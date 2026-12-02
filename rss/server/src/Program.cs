using RssServer;

Config cfg;
try
{
    cfg = Config.Load(Environment.GetEnvironmentVariable);
}
catch (ConfigException e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

// `--sync`: one manual sync (merge other machines' state files into the DB, rewrite this machine's) and exit.
if (args.Contains("--sync"))
{
    if (cfg.SyncDir == "")
    {
        Console.Error.WriteLine("--sync needs RSS_SYNC_DIR");
        return 1;
    }
    using var logs = LoggerFactory.Create(b => b.AddSimpleConsole(o => o.SingleLine = true));
    var store = new SqliteStore(cfg.DbPath);
    var sync = new Sync(store, cfg, new Fetcher(store, cfg, logs.CreateLogger<Fetcher>()), logs.CreateLogger<Sync>());
    await sync.RunOnce(CancellationToken.None);
    Console.WriteLine($"synced: {Path.Combine(cfg.SyncDir, "state", cfg.Profile)}");
    return 0;
}

await Api.Build(cfg).RunAsync();
return 0;
