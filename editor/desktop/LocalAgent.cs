using System.Diagnostics;
using System.Text;
using System.Text.Json;
using EditorCore;

namespace EditorDesktop;

/// Runs a local CLI agent ("claude" or "antigravity") in conversation-only mode with cancellation support.
/// Mirrors the repo's proven CLI flags (clip_host.mjs / Summarizer.cs) while staying self-contained inside editor/.
static class LocalAgent
{
    public const string Claude = ChatAgentCatalog.Claude, Antigravity = ChatAgentCatalog.Antigravity;

    public static string Normalize(string? id) => ChatAgentCatalog.NormalizeAgent(id);
    public static string Label(string? id) => ChatAgentCatalog.AgentLabel(id);
    public static string Icon(string? id) => ChatAgentCatalog.AgentIcon(id);
    public static string Next(string? id) => ChatAgentCatalog.NextAgent(id);

    static string? FindBinary(string name)
    {
        var dirs = new List<string>();
        if (Environment.GetEnvironmentVariable("PATH") is { } envPath)
            dirs.AddRange(envPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (!string.IsNullOrEmpty(local))
            {
                dirs.Add(Path.Combine(local, "Microsoft", "WinGet", "Links"));
                // WinGet puts claude.exe under Packages\<package> and adds that folder to the user PATH;
                // a process started before the install still has the old PATH, so search the folders directly.
                var packages = Path.Combine(local, "Microsoft", "WinGet", "Packages");
                if (Directory.Exists(packages)) dirs.AddRange(Directory.GetDirectories(packages));
            }
            if (!string.IsNullOrEmpty(roaming)) dirs.Add(Path.Combine(roaming, "npm"));
            if (!string.IsNullOrEmpty(home)) dirs.Add(Path.Combine(home, ".local", "bin"));
        }
        else
        {
            dirs.AddRange(["/opt/homebrew/bin", "/usr/local/bin"]);
            if (!string.IsNullOrEmpty(home)) dirs.Add(Path.Combine(home, ".local", "bin"));
        }

        string[] names = OperatingSystem.IsWindows() ? [$"{name}.exe", $"{name}.cmd", $"{name}.bat", name] : [name];
        foreach (var dir in dirs)
            foreach (var candidate in names)
            {
                var full = Path.Combine(dir, candidate);
                if (File.Exists(full)) return full;
            }
        return null;
    }

    public static async Task<string> RunAsync(
        string? agentId,
        string systemPrompt,
        string input,
        CancellationToken ct,
        string? modelId = null,
        string? effort = null,
        bool forEdit = false)
    {
        var kind = Normalize(agentId);
        var binName = kind == Antigravity ? "agy" : "claude";
        var bin = FindBinary(binName)
            ?? throw new InvalidOperationException($"{binName} CLI를 찾지 못했어요. 설치 및 PATH 설정을 확인해 주세요.");

        var (cliModel, cliEffort, _) = ChatAgentCatalog.ResolveInvocation(kind, modelId, effort, forEdit);
        var psi = CreateStartInfo(bin, kind, systemPrompt, cliModel, cliEffort, forEdit);
        var stdinPayload = kind == Antigravity
            ? JsonSerializer.Serialize(new
            {
                @event = "user",
                message = new { content = $"{systemPrompt}\n\n{input}" },
            }) + "\n"
            : input;

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException($"{binName} 프로세스를 시작하지 못했어요.");

        await using var reg = ct.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
        });

        var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = process.StandardError.ReadToEndAsync(ct);
        await process.StandardInput.WriteAsync(stdinPayload.AsMemory(), ct);
        process.StandardInput.Close();
        await process.WaitForExitAsync(ct);

        var stdout = await stdoutTask;
        var stderr = await stderrTask;

        if (kind == Antigravity && stdout.Contains("{\"event\":\"result\"", StringComparison.Ordinal))
            return ChatMarkdown.ExtractAgyResponse(stdout);

        if (process.ExitCode != 0)
        {
            var detail = (stderr + "\n" + stdout).Trim();
            throw new InvalidOperationException(detail.Length > 0 ? detail : $"{binName} 종료 코드 {process.ExitCode}");
        }

        var answer = kind == Antigravity ? ChatMarkdown.ExtractAgyResponse(stdout) : stdout.Trim();
        if (answer.Length == 0)
            throw new InvalidOperationException($"{Label(kind)}가 빈 응답을 돌려줬어요.");
        return answer;
    }

    // Claude may only search/read the web: no file or shell tools. --allowedTools because print mode can't ask for permission.
    const string WebTools = "WebSearch,WebFetch";

    static ProcessStartInfo CreateStartInfo(
        string bin,
        string kind,
        string systemPrompt,
        string cliModel,
        string? cliEffort,
        bool forEdit)
    {
        List<string> args;
        if (kind == Antigravity)
        {
            args = ["--input-format", "stream-json", "--output-format", "stream-json", "--model", cliModel,
                    "--sandbox", "--disable-slash-commands", "-p="];
        }
        else
        {
            args = ["-p", "--model", cliModel];
            if (!string.IsNullOrEmpty(cliEffort)) args.AddRange(["--effort", cliEffort]);
            args.AddRange(["--system-prompt", systemPrompt]);
            if (forEdit) args.AddRange(["--tools", ""]);
            else args.AddRange(["--tools", WebTools, "--allowedTools", WebTools]);
            args.AddRange(["--no-session-persistence", "--setting-sources", "", "--strict-mcp-config"]);
        }

        var psi = new ProcessStartInfo
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetTempPath(), // isolate from repo CLAUDE.md / hooks
            CreateNoWindow = true,
            UseShellExecute = false,
        };

        // Windows npm shims (.cmd / .bat) run via cmd.exe; single-line systemPrompt avoids cmd newline truncation.
        if (OperatingSystem.IsWindows() && (bin.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || bin.EndsWith(".bat", StringComparison.OrdinalIgnoreCase)))
        {
            psi.FileName = Environment.GetEnvironmentVariable("ComSpec") is { Length: > 0 } cmd ? cmd : "cmd.exe";
            psi.ArgumentList.Add("/d");
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add(bin);
        }
        else
        {
            psi.FileName = bin;
        }

        foreach (var a in args) psi.ArgumentList.Add(a);
        return psi;
    }
}
