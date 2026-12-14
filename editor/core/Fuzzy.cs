namespace EditorCore;

/// fzf-style fuzzy matching for pickers. Space-separated terms must all match (any order); each term matches as a
/// subsequence. Smart case: a term with an uppercase letter is case-sensitive. Higher score = better match.
/// ponytail: Hangul matches whole syllables only; add 초성 (initial consonant) matching if wanted.
public static class Fuzzy
{
    public readonly record struct Match(int Score, int[] Positions);

    /// null when some term doesn't match. An empty query matches everything with score 0.
    public static Match? Score(string query, string text)
    {
        var total = 0;
        var positions = new SortedSet<int>();
        foreach (var term in query.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Term(term, text) is not { } m) return null;
            total += m.Score;
            positions.UnionWith(m.Positions);
        }
        return new Match(total, [.. positions]);
    }

    /// Items that match, best first; ties keep shorter text first, then the original order.
    public static List<(T Item, Match Match)> Filter<T>(string query, IEnumerable<T> items, Func<T, string> text, int limit = int.MaxValue) =>
        items.Select((item, i) => (item, i, m: Score(query, text(item)), len: text(item).Length))
            .Where(x => x.m != null)
            .OrderByDescending(x => x.m!.Value.Score).ThenBy(x => x.len).ThenBy(x => x.i)
            .Take(limit)
            .Select(x => (x.item, x.m!.Value))
            .ToList();

    const int MatchBonus = 16, BoundaryBonus = 8, ConsecutiveBonus = 12, FirstCharBonus = 8, GapPenalty = 1;

    /// Best-scoring subsequence alignment by DP over (query char, text position); O(|term| * |text|).
    static Match? Term(string term, string text)
    {
        var caseSensitive = term.Any(char.IsUpper);
        bool Eq(char a, char b) => caseSensitive ? a == b : char.ToLowerInvariant(a) == char.ToLowerInvariant(b);
        int n = term.Length, m = text.Length;
        if (n > m) return null;
        // best[i, j]: best score with term[..i+1] matched and term[i] at text[j]; from[i, j]: where term[i-1] was.
        var best = new int[n, m];
        var from = new int[n, m];
        const int None = int.MinValue / 2;
        for (var i = 0; i < n; i++)
        {
            var bestPrev = None;   // max over k < j of best[i-1, k] - gap penalty up to j
            var bestPrevAt = -1;
            for (var j = 0; j < m; j++)
            {
                if (i > 0 && j > 0)
                {
                    // Extend the running best from earlier positions by one more gap char.
                    if (bestPrev != None) bestPrev -= GapPenalty;
                    if (best[i - 1, j - 1] != None && best[i - 1, j - 1] > bestPrev)
                        (bestPrev, bestPrevAt) = (best[i - 1, j - 1], j - 1);
                }
                if (!Eq(term[i], text[j]))
                {
                    best[i, j] = None;
                    continue;
                }
                var bonus = MatchBonus + Boundary(text, j);
                if (i == 0)
                {
                    best[i, j] = bonus + (j == 0 ? FirstCharBonus : 0) - Math.Min(j, 10) * GapPenalty;
                    from[i, j] = -1;
                    continue;
                }
                // Consecutive with the previous term char beats any gapped option.
                var consecutive = best[i - 1, j - 1 < 0 ? 0 : j - 1];
                if (j > 0 && consecutive != None && consecutive + ConsecutiveBonus >= bestPrev)
                {
                    best[i, j] = consecutive + bonus + ConsecutiveBonus;
                    from[i, j] = j - 1;
                }
                else if (bestPrev != None)
                {
                    best[i, j] = bestPrev + bonus;
                    from[i, j] = bestPrevAt;
                }
                else best[i, j] = None;
            }
        }
        var end = -1;
        for (var j = 0; j < m; j++)
            if (best[n - 1, j] != None && (end < 0 || best[n - 1, j] > best[n - 1, end])) end = j;
        if (end < 0) return null;
        var positions = new int[n];
        for (int i = n - 1, j = end; i >= 0; j = from[i, j], i--) positions[i] = j;
        return new Match(best[n - 1, end], positions);
    }

    /// Start of a word: after a separator, or a lower→upper (camelCase) step.
    static int Boundary(string text, int j)
    {
        if (j == 0) return BoundaryBonus;
        var prev = text[j - 1];
        if (prev is '/' or '\\' or '_' or '-' or '.' or ' ' or '(' or ':') return BoundaryBonus;
        return char.IsLower(prev) && char.IsUpper(text[j]) ? BoundaryBonus : 0;
    }
}
