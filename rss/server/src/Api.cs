// HTTP API v1 (contract: rss/docs/api.ai.md) and the web app.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.FileProviders;

namespace RssServer;

/// A client error with its status code and message.
public sealed class ApiException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

public static class Api
{
    public const string BasePath = "/api/v1";

    public static WebApplication Build(Config cfg)
    {
        var builder = WebApplication.CreateSlimBuilder();
        var addr = cfg.Addr.StartsWith(':') ? "*" + cfg.Addr : cfg.Addr; // Go-style ":8080" = all interfaces
        builder.WebHost.UseUrls("http://" + addr);
        builder.WebHost.ConfigureKestrel(o => o.Limits.RequestHeadersTimeout = cfg.ReadHeaderTimeout);
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = cfg.ShutdownTimeout);
        builder.Services.AddSingleton(cfg);
        builder.Services.AddSingleton<IStore>(_ => new SqliteStore(cfg.DbPath));
        builder.Services.AddSingleton<Fetcher>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<Fetcher>());
        builder.Services.AddHostedService<Sync>();

        var app = builder.Build();
        app.Use(HandleErrors);
        app.UseWhen(c => c.Request.Path.StartsWithSegments(BasePath), b => b.Use(Auth(cfg.Token)));
        if (cfg.WebDir != "")
        {
            // Static files with SPA fallback to index.html, so client-side (history mode) routes survive a reload.
            var files = new StaticFileOptions { FileProvider = new PhysicalFileProvider(Path.GetFullPath(cfg.WebDir)) };
            app.UseStaticFiles(files);
            app.MapFallbackToFile("index.html", files);
        }
        MapApi(app.MapGroup(BasePath), cfg);
        app.MapFallback(BasePath + "/{**rest}", () => Results.Json(new { error = "not found" }, statusCode: 404));
        return app;
    }

    static void MapApi(RouteGroupBuilder api, Config cfg)
    {
        api.MapGet("/feeds", (IStore st) => st.ListFeeds());

        api.MapPost("/feeds", async (HttpContext ctx, IStore st, Fetcher f) =>
        {
            var input = await Body<AddFeedInput>(ctx, cfg.MaxJsonBytes);
            if (!ValidFeedUrl(input.Url)) throw new ApiException(400, "url must be an absolute http(s) URL");
            var fd = st.AddFeed(input.Url!, input.Category ?? "");
            return Results.Json(await f.Refresh(fd.Id, ctx.RequestAborted), statusCode: 201);
        });

        api.MapDelete("/feeds/{id}", (string id, IStore st) =>
        {
            st.DeleteFeed(ParseId(id, "invalid id"));
            return Results.NoContent();
        });

        api.MapMethods("/feeds/{id}", ["PATCH"], async (string id, HttpContext ctx, IStore st) =>
        {
            var n = ParseId(id, "invalid id");
            var input = await Body<UpdateFeedInput>(ctx, cfg.MaxJsonBytes);
            if (input.Category is { } c) st.SetCategory(n, Category(c));
            return st.GetFeed(n);
        });

        api.MapPost("/categories/rename", async (HttpContext ctx, IStore st) =>
        {
            var input = await Body<RenameCategoryInput>(ctx, cfg.MaxJsonBytes);
            var (from, to) = (Category(input.From ?? ""), Category(input.To ?? ""));
            if (from == "") throw new ApiException(400, "from is required");
            return new { moved = st.RenameCategory(from, to) };
        });

        api.MapPost("/feeds/{id}/refresh", (string id, HttpContext ctx, Fetcher f) => f.Refresh(ParseId(id, "invalid id"), ctx.RequestAborted));

        api.MapGet("/entries", (HttpRequest req, IStore st) =>
        {
            var q = req.Query;
            long? feed = q["feed"] is { Count: > 0 } fv && fv[0] != "" ? ParseId(fv[0], "invalid feed") : null;
            var limit = cfg.PageDefault;
            if (q["limit"] is { Count: > 0 } lv && lv[0] != "")
            {
                if (!int.TryParse(lv[0], NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1)
                    throw new ApiException(400, "invalid limit");
                limit = Math.Min(n, cfg.PageMax);
            }
            Cursor? before = q["before"] is { Count: > 0 } bv && bv[0] != "" ? ParseCursor(bv[0]!) : null;

            // One extra row tells whether a next page exists.
            string? category = q["category"] is { Count: > 0 } cv && cv[0] != "" ? Category(cv[0]!) : null;
            var oldest = q["order"].ToString() switch
            {
                "" or "desc" => false,
                "asc" => true,
                _ => throw new ApiException(400, "invalid order"),
            };
            var entries = st.ListEntries(new EntryFilter(feed, q["unread"] == "1", q["starred"] == "1", limit + 1, before, category, Excludes(q), oldest));
            string? next = null;
            if (entries.Count > limit)
            {
                entries.RemoveRange(limit, entries.Count - limit);
                var last = entries[^1];
                next = $"{last.Published}:{last.Id}";
            }
            return new { entries, next };
        });

        api.MapGet("/entries/{id}", (string id, IStore st) => st.GetEntry(ParseId(id, "invalid id")));

        api.MapGet("/entries/{id}/article", async (string id, Fetcher f, HttpContext ctx) =>
        {
            var n = ParseId(id, "invalid id");
            try { return new { content = await f.Article(n, ctx.RequestAborted) }; }
            catch (Exception e) when (e is HttpRequestException or InvalidDataException
                                      || (e is TaskCanceledException && !ctx.RequestAborted.IsCancellationRequested))
            {
                throw new ApiException(502, "article: " + e.Message);
            }
        });

        api.MapMethods("/entries/{id}", ["PATCH"], async (string id, HttpContext ctx, IStore st) =>
        {
            var n = ParseId(id, "invalid id");
            var input = await Body<UpdateEntryInput>(ctx, cfg.MaxJsonBytes);
            st.UpdateEntry(n, input.Read, input.Starred);
            return Results.NoContent();
        });

        api.MapPost("/entries/read-all", (HttpRequest req, IStore st) =>
        {
            long? feed = req.Query["feed"] is { Count: > 0 } fv && fv[0] != "" ? ParseId(fv[0], "invalid feed") : null;
            string? category = req.Query["category"] is { Count: > 0 } cv && cv[0] != "" ? Category(cv[0]!) : null;
            st.MarkAllRead(feed, category, Excludes(req.Query));
            return Results.NoContent();
        });

        api.MapGet("/unread", (IStore st) =>
        {
            var (feeds, total) = st.UnreadCounts();
            return new { feeds, total };
        });

        api.MapGet("/opml", async (HttpContext ctx, IStore st) =>
        {
            var items = st.ListFeeds().Select(f => new OpmlItem(f.Url, f.Title, f.SiteUrl, f.Category));
            var buf = new MemoryStream();
            Opml.Write(buf, "rss subscriptions", items);
            ctx.Response.ContentType = "text/x-opml; charset=utf-8";
            ctx.Response.Headers.ContentDisposition = "attachment; filename=\"subscriptions.opml\"";
            await ctx.Response.Body.WriteAsync(buf.ToArray());
        });

        api.MapPost("/opml", async (HttpContext ctx, IStore st, Fetcher f) =>
        {
            ctx.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = cfg.MaxOpmlBytes;
            List<OpmlItem> items;
            try
            {
                // Buffer first: XmlReader reads synchronously, which Kestrel disallows on the request body.
                var buf = new MemoryStream();
                await ctx.Request.Body.CopyToAsync(buf, ctx.RequestAborted);
                buf.Position = 0;
                items = Opml.Parse(buf);
            }
            catch (Exception e) when (e is XmlException or FormatException or BadHttpRequestException)
            {
                throw new ApiException(400, "invalid opml: " + e.Message);
            }
            int added = 0, skipped = 0;
            foreach (var it in items)
            {
                if (!ValidFeedUrl(it.Url))
                {
                    skipped++;
                    continue;
                }
                try
                {
                    st.AddFeed(it.Url, it.Category);
                    added++;
                }
                catch (DuplicateException) { skipped++; }
            }
            // Fetch in the background: an import may hold many feeds.
            if (added > 0) _ = Task.Run(() => f.RefreshAll(CancellationToken.None));
            return new { added, skipped };
        });
    }

    sealed record AddFeedInput(string? Url, string? Category);
    sealed record UpdateEntryInput(bool? Read, bool? Starred);
    sealed record UpdateFeedInput(string? Category);
    sealed record RenameCategoryInput(string? From, string? To);

    /// Folder path "a/b": segments trimmed, empty ones dropped ("" = no folder).
    // Repeatable ?exclude=<folder>; each hides that folder and its subfolders.
    static List<string> Excludes(IQueryCollection q) => [.. q["exclude"].Select(v => Category(v ?? "")).Where(v => v != "")];

    public static string Category(string raw) =>
        string.Join('/', raw.Split('/').Select(s => s.Trim()).Where(s => s != ""));

    static Func<HttpContext, RequestDelegate, Task> Auth(string token)
    {
        var want = Encoding.UTF8.GetBytes("Bearer " + token);
        return (ctx, next) =>
        {
            var got = Encoding.UTF8.GetBytes(ctx.Request.Headers.Authorization.ToString());
            return CryptographicOperations.FixedTimeEquals(got, want) ? next(ctx) : WriteErr(ctx, 401, "unauthorized");
        };
    }

    /// Maps domain errors to status codes; unknown errors are logged and hidden.
    static async Task HandleErrors(HttpContext ctx, RequestDelegate next)
    {
        try
        {
            await next(ctx);
        }
        catch (Exception e) when (!ctx.Response.HasStarted && !ctx.RequestAborted.IsCancellationRequested)
        {
            var (status, msg) = e switch
            {
                ApiException a => (a.Status, a.Message),
                NotFoundException => (404, "not found"),
                DuplicateException => (409, "already exists"),
                BadHttpRequestException b => (b.StatusCode, "bad request"),
                _ => (500, "internal error"),
            };
            if (status == 500) ctx.RequestServices.GetRequiredService<ILogger<WebApplication>>().LogError(e, "request failed");
            await WriteErr(ctx, status, msg);
        }
    }

    static Task WriteErr(HttpContext ctx, int status, string msg)
    {
        ctx.Response.StatusCode = status;
        return ctx.Response.WriteAsJsonAsync(new { error = msg });
    }

    static readonly JsonSerializerOptions JsonIn = new(JsonSerializerDefaults.Web);

    static async Task<T> Body<T>(HttpContext ctx, long maxBytes)
    {
        ctx.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = maxBytes;
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(ctx.Request.Body, JsonIn, ctx.RequestAborted)
                ?? throw new JsonException("null body");
        }
        catch (Exception e) when (e is JsonException or BadHttpRequestException)
        {
            throw new ApiException(400, "invalid json body");
        }
    }

    static long ParseId(string? v, string error) =>
        long.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : throw new ApiException(400, error);

    static Cursor ParseCursor(string v)
    {
        var parts = v.Split(':');
        if (parts.Length == 2 &&
            long.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var pub) &&
            long.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id))
        {
            return new Cursor(pub, id);
        }
        throw new ApiException(400, "invalid before");
    }

    internal static bool ValidFeedUrl(string? raw) =>
        Uri.TryCreate(raw, UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https") && u.Host != "";
}
