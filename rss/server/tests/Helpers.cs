using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace RssServer.Tests;

static class Helpers
{
    public static Config Cfg(Dictionary<string, string>? env = null)
    {
        env ??= [];
        env.TryAdd("RSS_TOKEN", "secret");
        return Config.Load(k => env.GetValueOrDefault(k));
    }

    /// A temp directory removed on dispose (SQLite pools are cleared first so the file isn't locked).
    public sealed class TempDir : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("rss-test-").FullName;
        public string File(string name) => System.IO.Path.Combine(Path, name);

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            // git marks its object files read-only, which Directory.Delete refuses on Windows.
            foreach (var f in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories)) System.IO.File.SetAttributes(f, FileAttributes.Normal);
            try { Directory.Delete(Path, true); } catch (IOException) { }
        }
    }

    /// Starts an app on a random loopback port and returns its base URL.
    public static async Task<string> Start(WebApplication app)
    {
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
    }

    /// A tiny HTTP server for test feeds.
    public static async Task<(WebApplication App, string Url)> FeedServer(RequestDelegate handler)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        app.Run(handler);
        return (app, await Start(app));
    }
}
