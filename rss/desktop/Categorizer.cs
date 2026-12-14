using System.Text.RegularExpressions;

namespace RssDesktop;

/// Weights for TF-IDF categorization; edited in the list's "분류 가중치" popup and saved with the settings.
/// Boosts: "word=factor" lines multiplying a term's weight (0 drops it).
public sealed record CategoryWeights(double Title = 3, double Body = 1, double Feed = 0, int Clusters = 0, int MinDf = 2, string Boosts = "");

public sealed record EntryCategory(string Label, List<EntryItem> Items)
{
    public string Header => $"{Label} ({Items.Count})";
}

/// Groups the loaded entries by headline/body similarity: TF-IDF vectors → spherical k-means → label = top centroid terms.
// ponytail: plain k-means over the current page only (~100 entries); no persistence across pages. Swap in embeddings if keyword overlap is too sparse.
public static partial class Categorizer
{
    const string Other = "기타";

    public static List<EntryCategory> Group(IReadOnlyList<EntryItem> entries, CategoryWeights w)
    {
        var boosts = ParseBoosts(w.Boosts);
        var docs = entries.Select(e => Terms(e, w)).ToList();
        var df = docs.SelectMany(d => d.Keys).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
        var n = docs.Count;
        var vectors = docs.Select(d => Normalize(d
            .Where(kv => df[kv.Key] >= Math.Max(1, w.MinDf) && df[kv.Key] < n) // a term in every entry separates nothing
            .Select(kv => (kv.Key, kv.Value * Math.Log((double)n / df[kv.Key]) * boosts.GetValueOrDefault(kv.Key, 1)))
            .Where(kv => kv.Item2 > 0)
            .ToDictionary(kv => kv.Key, kv => kv.Item2))).ToList();

        var live = Enumerable.Range(0, n).Where(i => vectors[i].Count > 0).ToList();
        var k = Math.Min(live.Count, w.Clusters > 0 ? w.Clusters : (int)Math.Round(Math.Sqrt(live.Count / 2.0)));
        var assign = Enumerable.Repeat(-1, n).ToArray();
        var labels = new List<string>();
        if (k >= 2)
        {
            var centroids = KMeans(live.Select(i => vectors[i]).ToList(), k, out var a);
            for (var j = 0; j < live.Count; j++) assign[live[j]] = a[j];
            labels = centroids.Select(c => string.Join(" · ", c.OrderByDescending(kv => kv.Value).Take(3).Select(kv => kv.Key))).ToList();
        }

        var groups = Enumerable.Range(0, n).GroupBy(i => assign[i]).ToList();
        // Singletons say nothing about a "category"; they go to 기타 with the term-less entries.
        var other = groups.Where(g => g.Key < 0 || g.Count() < 2).SelectMany(g => g).ToList();
        var result = groups.Where(g => g.Key >= 0 && g.Count() >= 2)
            .OrderByDescending(g => g.Count())
            .Select(g => new EntryCategory(labels[g.Key], [.. g.Select(i => entries[i])]))
            .ToList();
        if (other.Count > 0) result.Add(new EntryCategory(Other, [.. other.Order().Select(i => entries[i])]));
        return result;
    }

    static Dictionary<string, double> Terms(EntryItem e, CategoryWeights w)
    {
        var tf = new Dictionary<string, double>();
        void Add(string? text, double weight)
        {
            if (weight <= 0 || string.IsNullOrEmpty(text)) return;
            foreach (var t in Tokens(text)) tf[t] = tf.GetValueOrDefault(t) + weight;
        }
        Add(e.Dto.Title, w.Title);
        // ponytail: body = first 1000 chars of tag-stripped content; the lead carries the topic, the rest is noise.
        if (e.Dto.Content is { } c) Add(Truncate(Tag().Replace(c, " "), 1000), w.Body);
        Add(e.FeedTitle, w.Feed);
        return tf;
    }

    static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    public static IEnumerable<string> Tokens(string text)
    {
        foreach (Match m in Word().Matches(System.Net.WebUtility.HtmlDecode(text).ToLowerInvariant()))
        {
            var t = m.Value;
            if (IsHangul(t[0])) t = StripJosa(t);
            if (t.Length < 2 || char.IsDigit(t[0]) || Stop.Contains(t)) continue;
            yield return t;
        }
    }

    static bool IsHangul(char c) => c is >= '가' and <= '힣';

    // ponytail: suffix list instead of a morphological analyzer; catches the common particles only.
    static readonly string[] Josa = ["에서는", "으로는", "에게서", "에서", "으로", "에게", "까지", "부터", "보다", "처럼", "이나", "하고",
        "은", "는", "이", "가", "을", "를", "의", "에", "도", "로", "와", "과", "만"];

    static string StripJosa(string t)
    {
        foreach (var j in Josa)
            if (t.Length > j.Length + 1 && t.EndsWith(j)) return t[..^j.Length];
        return t;
    }

    static readonly HashSet<string> Stop =
    [
        "the", "and", "for", "with", "from", "that", "this", "are", "was", "were", "you", "your", "how", "what", "why", "who", "when",
        "its", "it's", "into", "about", "over", "after", "not", "but", "can", "will", "has", "have", "had", "new", "all", "more", "now",
        "out", "our", "their", "they", "his", "her", "one", "two", "than", "just", "via", "show", "ask", "hn", "is", "of", "to", "in",
        "on", "an", "as", "at", "by", "be", "or", "we", "my", "do", "if", "up", "so", "no", "vs", "https", "http", "www", "com",
        "nbsp", "amp", "quot", "있다", "없다", "하는", "했다", "한다", "위해", "통해", "대한", "관련", "이번", "지난", "오늘", "기자",
    ];

    static Dictionary<string, double> ParseBoosts(string s) =>
        s.Split(['\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split('=', 2, StringSplitOptions.TrimEntries))
            .Where(p => p.Length == 2 && double.TryParse(p[1], out _))
            .GroupBy(p => p[0].ToLowerInvariant())
            .ToDictionary(g => g.Key, g => double.Parse(g.Last()[1]));

    static Dictionary<string, double> Normalize(Dictionary<string, double> v)
    {
        var len = Math.Sqrt(v.Values.Sum(x => x * x));
        return len == 0 ? v : v.ToDictionary(kv => kv.Key, kv => kv.Value / len);
    }

    static double Dot(Dictionary<string, double> a, Dictionary<string, double> b)
    {
        if (a.Count > b.Count) (a, b) = (b, a);
        return a.Sum(kv => b.TryGetValue(kv.Key, out var y) ? kv.Value * y : 0);
    }

    /// Spherical k-means (cosine) with deterministic farthest-first seeding, so the same list groups the same way.
    static List<Dictionary<string, double>> KMeans(List<Dictionary<string, double>> v, int k, out int[] assign)
    {
        var centroids = new List<Dictionary<string, double>> { v[0] };
        while (centroids.Count < k)
            centroids.Add(v.MinBy(x => centroids.Max(c => Dot(x, c)))!);
        assign = new int[v.Count];
        for (var iter = 0; iter < 30; iter++)
        {
            var moved = false;
            for (var i = 0; i < v.Count; i++)
            {
                var best = 0;
                var bestSim = double.MinValue;
                for (var c = 0; c < k; c++)
                {
                    var s = Dot(v[i], centroids[c]);
                    if (s > bestSim) (best, bestSim) = (c, s);
                }
                if (iter == 0 || assign[i] != best) moved = true;
                assign[i] = best;
            }
            if (!moved) break;
            for (var c = 0; c < k; c++)
            {
                var sum = new Dictionary<string, double>();
                for (var i = 0; i < v.Count; i++)
                    if (assign[i] == c)
                        foreach (var (t, x) in v[i]) sum[t] = sum.GetValueOrDefault(t) + x;
                if (sum.Count > 0) centroids[c] = Normalize(sum);
            }
        }
        return centroids;
    }

    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}'+#.-]*[\p{L}\p{N}+#]|[\p{L}\p{N}]")]
    private static partial Regex Word();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();
}
