using EditorCore;

public class FuzzyTests
{
    [Theory]
    [InlineData("abc", "a_b_c", new[] { 0, 2, 4 })]
    [InlineData("ff", "FindFiles", new[] { 0, 4 })]          // word starts beat inner letters
    [InlineData("plan", "docs/explanation/plan.md", new[] { 17, 18, 19, 20 })] // consecutive at a boundary
    [InlineData("디렉", "작업 디렉터리 설정", new[] { 3, 4 })]
    [InlineData("md plan", "docs/plan.md", new[] { 5, 6, 7, 8, 10, 11 })] // terms in any order
    public void Positions(string query, string text, int[] expected) =>
        Assert.Equal(expected, Fuzzy.Score(query, text)!.Value.Positions);

    [Theory]
    [InlineData("xyz", "abc")]
    [InlineData("Plan", "plan.md")]   // smart case: uppercase in the query is exact
    [InlineData("abcd", "abc")]
    [InlineData("plan zzz", "plan.md")]
    public void NoMatch(string query, string text) => Assert.Null(Fuzzy.Score(query, text));

    [Fact]
    public void EmptyQueryKeepsOrder() =>
        Assert.Equal(["b", "a"], Fuzzy.Filter("", ["b", "a"], s => s).Select(x => x.Item));

    [Fact]
    public void BestFirst() =>
        Assert.Equal("docs/plan.md", Fuzzy.Filter("plan", ["p_l_a_n.txt", "explanation.md", "docs/plan.md"], s => s)[0].Item);
}
