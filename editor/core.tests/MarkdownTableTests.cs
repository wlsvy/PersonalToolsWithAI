using EditorCore;

public class MarkdownTableTests
{
    static TableRow?[] Find(string text) => MarkdownTable.Find(text, MarkdownSyntax.Parse(text));

    [Fact]
    public void FindsHeaderDelimiterAndBodyRows()
    {
        var rows = Find("앞 문단\n\n| 이름 | 값 |\n|:--|--:|\n| a | 1 |\n| b \\| c | 2 |\n\n뒤");
        Assert.Null(rows[0]);
        Assert.Null(rows[1]);
        Assert.Equal(TableRowKind.Header, rows[2]!.Kind);
        Assert.Equal(["이름", "값"], rows[2]!.Cells);
        Assert.Equal([TableAlign.Left, TableAlign.Right], rows[3]!.Aligns);
        Assert.Equal(TableRowKind.Delimiter, rows[3]!.Kind);
        Assert.Equal(["b | c", "2"], rows[5]!.Cells);
        Assert.All(rows[2..6], r => { Assert.Equal(2, r!.First); Assert.Equal(5, r.Last); });
        Assert.Null(rows[6]);
        Assert.Null(rows[7]);
    }

    [Fact]
    public void MismatchedOrFencedTablesAreNotTables()
    {
        Assert.All(Find("| a | b |\n|---|\n| 1 | 2 |"), Assert.Null);
        Assert.All(Find("| a | b |\n| 1 | 2 |"), Assert.Null);
        Assert.All(Find("```\n| a | b |\n|---|---|\n| 1 | 2 |\n```"), Assert.Null);
    }

    [Fact]
    public void TableWithoutOuterPipesAndWithCenterAlign()
    {
        var rows = Find("a | b\n:-: | -\n1 | 2");
        Assert.Equal([TableAlign.Center, TableAlign.Left], rows[1]!.Aligns);
        Assert.Equal(["1", "2"], rows[2]!.Cells);
    }
}
