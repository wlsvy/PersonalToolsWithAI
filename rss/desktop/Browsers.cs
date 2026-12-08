// Opens links in a chosen Chromium browser profile (Edge or Chrome) instead of the OS default browser.
using System.Diagnostics;
using System.Text.Json;

namespace RssDesktop;

/// Profile folder name (what --profile-directory wants) and a label for the picker.
public sealed record BrowserProfile(string Dir, string Label)
{
    public override string ToString() => Label;
}

public static class Browsers
{
    /// "default" = OS default browser (no profile choice).
    public static readonly string[] Kinds = ["default", "edge", "chrome"];

    public static string Label(string kind) => kind switch { "edge" => "Microsoft Edge", "chrome" => "Google Chrome", _ => "기본 브라우저" };

    static readonly string LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    static (string Exe, string UserData)? Paths(string kind) => kind switch
    {
        "edge" => (Find(@"Microsoft\Edge\Application\msedge.exe"), Path.Combine(LocalAppData, @"Microsoft\Edge\User Data")),
        "chrome" => (Find(@"Google\Chrome\Application\chrome.exe"), Path.Combine(LocalAppData, @"Google\Chrome\User Data")),
        _ => null,
    };

    // Standard install locations (machine-wide x86/x64, then per-user).
    static string Find(string relative) =>
        new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData }
            .Select(f => Path.Combine(Environment.GetFolderPath(f), relative)).FirstOrDefault(File.Exists) ?? "";

    /// Profiles listed in the browser's "Local State" (profile.info_cache), labelled "name (account)".
    public static List<BrowserProfile> Profiles(string kind)
    {
        if (Paths(kind) is not { } p) return [];
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(p.UserData, "Local State")));
            var cache = doc.RootElement.GetProperty("profile").GetProperty("info_cache");
            return [.. cache.EnumerateObject().Select(e =>
            {
                string S(string n) => e.Value.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
                var label = S("name") is { Length: > 0 } name ? name : e.Name;
                return new BrowserProfile(e.Name, S("user_name") is { Length: > 0 } user ? $"{label} ({user})" : label);
            }).OrderBy(b => b.Dir, StringComparer.Ordinal)];
        }
        catch (Exception) { return []; } // browser not installed or never started
    }

    /// Opens an http(s) link in that browser/profile; false when it can't (default kind, browser missing), so the caller falls back.
    public static bool TryOpen(string kind, string profile, Uri uri)
    {
        if (Paths(kind) is not { Exe.Length: > 0 } p || uri.Scheme is not ("http" or "https")) return false;
        // Shell execute: CreateProcess would duplicate this GUI app's std handles, which fails (Win32 50) when they aren't real
        // handles (e.g. started from a Git Bash terminal).
        var psi = new ProcessStartInfo(p.Exe) { UseShellExecute = true };
        if (profile != "") psi.ArgumentList.Add("--profile-directory=" + profile);
        psi.ArgumentList.Add(uri.AbsoluteUri);
        using var _ = Process.Start(psi);
        return true;
    }
}
