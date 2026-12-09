// Reader "hop" (like hop.nvim and mytools' hop): `f` labels each visible sentence of the body,
// typing a label selects that sentence. Pure parts here; the overlay and keys live in MainWindow.
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace RssDesktop;

public static partial class Hop
{
    const string Keys = "asdfghjklqweruiopzxcvnm";

    static Hop()
    {
        // ponytail: self-check instead of a desktop test project; runs in Debug on first use.
        Debug.Assert(Sentences("  첫 문장. Second!\n셋째  ") is [(2, 5), (8, 7), (16, 2)]);
        Debug.Assert(Labels(30) is var l && l.Distinct().Count() == 30 && l.All(x => x.Length == 2));
    }

    /// Sentence (start, length): ends at . ! ? 。 … followed by whitespace, or at a line break. Surrounding spaces excluded.
    public static List<(int Start, int Length)> Sentences(string text) =>
        SentenceRx().Matches(text).Select(m => (m.Index, m.Length)).ToList();

    [GeneratedRegex(@"\S(?:[^\n]*?[.!?。…]+(?=\s|$)|[^\n]*?(?=[^\S\n]*(?:\n|$)))")]
    private static partial Regex SentenceRx();

    /// n labels of one fixed length, so no label is a prefix of another.
    public static List<string> Labels(int n)
    {
        var len = 1;
        while (Math.Pow(Keys.Length, len) < n) len++;
        var res = new List<string>(n);
        for (var i = 0; i < n; i++)
        {
            var s = "";
            for (int k = 0, x = i; k < len; k++, x /= Keys.Length) s = Keys[x % Keys.Length] + s;
            res.Add(s);
        }
        return res;
    }
}
