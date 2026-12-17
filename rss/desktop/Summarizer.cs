// Claude summaries and translations, done the way the mytools extension does them (native-host/clip_host.mjs):
// `claude -p` with native-host/prompts/summary.md (or prompts/sites/<host label>.md when one matches the link's host)
// or prompts/translate.md.
using System.Diagnostics;
using System.Text;

namespace RssDesktop;

public static class Summarizer
{
    static readonly string CacheDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "rss-desktop", "summaries");

    public const string Summary = "summary", Translation = "translation";
    public static readonly string[] Kinds = [Summary, Translation];

    /// Active profile ("" = default). Entry ids restart per server DB, so each profile keeps its own cache folder.
    public static string Profile { get; set; } = "";

    static string CachePath(long id, string kind)
    {
        var dir = Profile == "" ? CacheDir
            : Path.Combine(CacheDir, string.Concat(Profile.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)));
        return Path.Combine(dir, kind == Summary ? $"{id}.md" : $"{id}.ko.md");
    }

    /// Deletes saved summaries/translations older than maxAge (by when they were made), across all profiles.
    // ponytail: age from the write time, so a result read often still expires; touch on read if that matters.
    public static void Prune(TimeSpan maxAge)
    {
        if (!Directory.Exists(CacheDir)) return;
        var cutoff = DateTime.UtcNow - maxAge;
        foreach (var f in Directory.EnumerateFiles(CacheDir, "*.md", SearchOption.AllDirectories))
        {
            try { if (File.GetLastWriteTimeUtc(f) < cutoff) File.Delete(f); }
            catch (IOException) { } // in use or gone: try again next start
        }
    }

    public static string? Cached(long id, string kind) => File.Exists(CachePath(id, kind)) ? File.ReadAllText(CachePath(id, kind)) : null;

    /// The repo's native-host/prompts, found by walking up from the app (it runs from rss/desktop/bin/...).
    // ponytail: assumes the app runs inside this repo checkout; add a setting if it's ever installed elsewhere.
    static string? PromptDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var dir = Path.Combine(d.FullName, "native-host", "prompts");
            if (File.Exists(Path.Combine(dir, "summary.md"))) return dir;
        }
        return null;
    }

    /// Same rule as clip_host.mjs summaryPrompt(): a sites/<key>.md wins when key is one of the host's labels
    /// (www.hankyung.com matches hankyung, nothankyung.com doesn't).
    static string PromptFile(string dir, string url)
    {
        var labels = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Split('.') : [];
        var sites = Path.Combine(dir, "sites");
        var key = Directory.Exists(sites)
            ? Directory.EnumerateFiles(sites, "*.md").Select(Path.GetFileNameWithoutExtension).FirstOrDefault(k => labels.Contains(k))
            : null;
        return key != null ? Path.Combine(sites, key + ".md") : Path.Combine(dir, "summary.md");
    }

    public static async Task<string> Run(string kind, long id, string url, string text)
    {
        var dir = PromptDir() ?? throw new InvalidOperationException("native-host/prompts/summary.md를 찾지 못했습니다.");
        var cachePath = CachePath(id, kind); // fixed now, so switching profiles mid-run can't misfile the result
        var summary = await Claude(await File.ReadAllTextAsync(kind == Summary ? PromptFile(dir, url) : Path.Combine(dir, "translate.md")), text);
        Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
        await File.WriteAllTextAsync(cachePath, summary);
        return summary;
    }

    /// A question about the article (R64), with prompts/chat.md like the extension's chat; input is chat-shaped
    /// (<document>, <summary>, <history>, <question>). Not cached.
    public static async Task<string> Ask(string input)
    {
        var dir = PromptDir() ?? throw new InvalidOperationException("native-host/prompts/summary.md를 찾지 못했습니다.");
        return await Claude(await File.ReadAllTextAsync(Path.Combine(dir, "chat.md")), input);
    }

    static async Task<string> Claude(string systemPrompt, string input)
    {
        var psi = new ProcessStartInfo("claude")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetTempPath(), // keep this repo's CLAUDE.md/.claude out of it
            CreateNoWindow = true,
        };
        // No tools (the input is untrusted web text); default login, but no global CLAUDE.md, plugins, hooks or MCP.
        foreach (var a in new[] { "-p", "--model", "sonnet", "--system-prompt", systemPrompt,
                     "--tools", "", "--no-session-persistence", "--setting-sources", "", "--strict-mcp-config" })
            psi.ArgumentList.Add(a);

        using var p = Process.Start(psi) ?? throw new InvalidOperationException("claude를 실행하지 못했습니다.");
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        await p.StandardInput.WriteAsync(input);
        p.StandardInput.Close();
        await p.WaitForExitAsync();
        if (p.ExitCode != 0)
            throw new InvalidOperationException(((await stderr) + (await stdout)).Trim() is { Length: > 0 } m ? m : $"claude exit {p.ExitCode}");
        return (await stdout).Trim();
    }
}
