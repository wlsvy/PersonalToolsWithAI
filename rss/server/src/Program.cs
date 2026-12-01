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

await Api.Build(cfg).RunAsync();
return 0;
