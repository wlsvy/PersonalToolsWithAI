// Claude summaries and translations, done the way the mytools extension does them (native-host/clip_host.mjs):
// `claude -p` with native-host/prompts/summary.md (or prompts/sites/<host label>.md when one matches the link's host)
// or prompts/translate.md.
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace RssDesktop;

public static class Summarizer
{
    static readonly string CacheDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "rss-desktop", "summaries");

    public const string Summary = "summary", Translation = "translation", Highlight = "highlight";
    /// Kinds shown in the panel; Highlight paints the reader body instead.
    public static readonly string[] Kinds = [Summary, Translation];

    /// Active profile ("" = default). Entry ids restart per server DB, so each profile keeps its own cache folder.
    public static string Profile { get; set; } = "";

    static string CachePath(long id, string kind)
    {
        var dir = Profile == "" ? CacheDir
            : Path.Combine(CacheDir, string.Concat(Profile.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)));
        return Path.Combine(dir, kind switch { Summary => $"{id}.md", Translation => $"{id}.ko.md", _ => $"{id}.{kind}.md" });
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
        var prompt = kind switch { Summary => PromptFile(dir, url), Translation => Path.Combine(dir, "translate.md"), _ => Path.Combine(dir, kind + ".md") };
        // prompts/examples/<same name> (the user's corrected picks) goes after the prompt when present.
        var examples = Path.Combine(dir, "examples", Path.GetFileName(prompt));
        var system = await File.ReadAllTextAsync(prompt) + (File.Exists(examples) ? "\n\n" + await File.ReadAllTextAsync(examples) : "");
        var summary = await Call(system, text);
        Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
        await File.WriteAllTextAsync(cachePath, summary);
        return summary;
    }

    /// A question about the article (R64), with prompts/chat.md like the extension's chat; input is chat-shaped
    /// (<document>, <summary>, <history>, <question>). Not cached.
    public static async Task<string> Ask(string input)
    {
        var dir = PromptDir() ?? throw new InvalidOperationException("native-host/prompts/summary.md를 찾지 못했습니다.");
        return await Call(await File.ReadAllTextAsync(Path.Combine(dir, "chat.md")), input);
    }

    /// Who runs summaries, translations and questions (settings). Same agents and arguments as native-host/clip_host.mjs AGENTS.
    public const string ClaudeAgent = "claude", AntigravityAgent = "antigravity";
    public static readonly string[] Agents = [ClaudeAgent, AntigravityAgent];
    public static string Label(string agent) => agent == AntigravityAgent ? "Antigravity" : "Claude";
    public static string Agent { get; set; } = ClaudeAgent;

    static Task<string> Call(string prompt, string input) => Agent == AntigravityAgent ? Antigravity(prompt, input) : Claude(prompt, input);

    static async Task<string> Claude(string systemPrompt, string input)
    {
        // No tools (the input is untrusted web text); default login, but no global CLAUDE.md, plugins, hooks or MCP.
        var (code, stdout, stderr) = await Exec("claude", ["-p", "--model", "sonnet", "--system-prompt", systemPrompt,
            "--tools", "", "--no-session-persistence", "--setting-sources", "", "--strict-mcp-config"], input);
        if (code != 0) throw new InvalidOperationException((stderr + stdout).Trim() is { Length: > 0 } m ? m : $"claude exit {code}");
        return stdout.Trim();
    }

    /// agy has no system-prompt or no-tools flag: the prompt goes in front of the message, and stdin is read only as stream-json.
    /// Write tools are auto-denied headless, but file reads can't be turned off (docs/features/ai-agent.ai.md); the reader shows plain text.
    static async Task<string> Antigravity(string prompt, string input)
    {
        var message = JsonSerializer.Serialize(new { @event = "user", message = new { content = prompt + "\n\n" + input } }) + "\n";
        var (code, stdout, stderr) = await Exec("agy", ["--input-format", "stream-json", "--output-format", "stream-json",
            "--model", "gemini-4-neon-medium", "--sandbox", "--disable-slash-commands", "-p="], message);
        // A failed run still prints a result line with the reason, so read it before the exit code.
        if (!stdout.Contains("{\"event\":\"result\"") && code != 0)
            throw new InvalidOperationException((stderr + stdout).Trim() is { Length: > 0 } m ? m : $"agy exit {code}");
        return AgyResponse(stdout);
    }

    /// The answer in agy's last stream-json result line (same rule as clip_host.mjs agyResponse).
    public static string AgyResponse(string stdout)
    {
        var line = stdout.Split('\n').LastOrDefault(l => l.StartsWith("{\"event\":\"result\""))
            ?? throw new InvalidOperationException("agy가 결과를 내지 않았습니다: " + stdout.Trim()[..Math.Min(500, stdout.Trim().Length)]);
        var r = JsonDocument.Parse(line).RootElement.GetProperty("result");
        if (r.GetProperty("status").GetString() != "SUCCESS")
            throw new InvalidOperationException("agy: " + (r.TryGetProperty("error", out var e) && e.GetString() is { Length: > 0 } msg ? msg : r.GetProperty("status").GetString()));
        return r.TryGetProperty("response", out var resp) && resp.GetString()?.Trim() is { Length: > 0 } text
            ? text : throw new InvalidOperationException("agy가 빈 답을 돌려줬습니다.");
    }

    static async Task<(int Code, string Stdout, string Stderr)> Exec(string bin, string[] args, string input)
    {
        var psi = new ProcessStartInfo(bin)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetTempPath(), // keep this repo's CLAUDE.md/.claude out of it
            CreateNoWindow = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"{bin}를 실행하지 못했습니다.");
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        await p.StandardInput.WriteAsync(input);
        p.StandardInput.Close();
        await p.WaitForExitAsync();
        return (p.ExitCode, await stdout, await stderr);
    }
}
