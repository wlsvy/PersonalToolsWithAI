using EditorCore;

public class BufferTreeTests
{
    static readonly string Root = Path.Combine(Path.GetTempPath(), "ws");
    static readonly char S = Path.DirectorySeparatorChar;

    static string P(params string[] parts) => Path.Combine([Root, .. parts]);

    static List<string> Lines(IEnumerable<(int, string?)> buffers) =>
        BufferTree.Build(Root, buffers).Select(r => $"{r.Prefix}{r.Label}{(r.BufferId is { } id ? $" #{id}" : "")}").ToList();

    [Fact]
    public void FoldersFirstCompactedWithGuides()
    {
        var lines = Lines([
            (3, P("b.md")),
            (1, P("proj", "editor", "docs", "plan.md")),
            (2, P("proj", "rss", "desktop", "Liquid.cs")),
            (4, P("proj", "editor", "desktop", "Preedit.cs")),
            (5, P("a.md")),
        ]);
        Assert.Equal([
            "proj",
            "├ editor",
            "│ ├ desktop",
            "│ │ └ Preedit.cs #4",
            "│ └ docs",
            "│   └ plan.md #1",
            $"└ rss{S}desktop",
            "  └ Liquid.cs #2",
            "a.md #5",
            "b.md #3",
        ], lines);
    }

    [Fact]
    public void FilesSortOrdinalLikeNeoTree() =>
        Assert.Equal(["Zeta.md #1", "alpha.md #2"], Lines([(2, P("alpha.md")), (1, P("Zeta.md"))]));

    [Fact]
    public void NoNameAndOutsideRoot()
    {
        var outside = Path.Combine(Path.GetTempPath(), "elsewhere", "x.txt");
        var lines = Lines([(1, null), (2, outside)]);
        Assert.Equal([Path.GetDirectoryName(outside)!, "└ x.txt #2", $"{BufferTree.NoName} #1"], lines);
    }
}
