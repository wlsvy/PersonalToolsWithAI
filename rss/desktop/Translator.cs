// Google Translate the way its Chrome extension calls it: no API key. Unofficial, so Google may change or throttle it
// (translate.googleapis.com?client=gtx already answers "automated queries" on the work network; this one doesn't).
// Words come back with dictionary meanings per part of speech (dt=bd); longer text gets a plain translation.
using System.Text;
using System.Text.Json;

namespace RssDesktop;

public static class Translator
{
    const string Endpoint = "https://clients5.google.com/translate_a/single?client=dict-chrome-ex&sl=auto&tl=ko&dt=t&dt=bd";
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    // ponytail: in-memory only, gone on restart; a disk cache like Summarizer's if repeat lookups get slow.
    static readonly Dictionary<string, string> Cache = [];

    public static async Task<string> Translate(string text, CancellationToken ct = default)
    {
        if (Cache.TryGetValue(text, out var hit)) return hit;
        // POST: a selected paragraph can be longer than a URL allows.
        using var res = await Http.PostAsync(Endpoint, new FormUrlEncodedContent([new("q", text)]), ct);
        res.EnsureSuccessStatusCode();
        var result = Format(JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)).RootElement);
        Cache[text] = result;
        return result;
    }

    /// [[["번역","원문",…],…], [["noun",["뜻",…],…],…] | null, …] → the translation, then "noun  뜻 · 뜻 · 뜻" lines.
    public static string Format(JsonElement root)
    {
        var sb = new StringBuilder();
        foreach (var seg in root[0].EnumerateArray())
            if (seg[0].ValueKind == JsonValueKind.String) sb.Append(seg[0].GetString());
        if (root.GetArrayLength() > 1 && root[1].ValueKind == JsonValueKind.Array)
            foreach (var pos in root[1].EnumerateArray())
                sb.Append('\n').Append(pos[0].GetString()).Append("  ")
                    .AppendJoin(" · ", pos[1].EnumerateArray().Take(5).Select(m => m.GetString()));
        return sb.ToString();
    }
}
