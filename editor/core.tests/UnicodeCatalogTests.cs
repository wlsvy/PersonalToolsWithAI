using EditorCore;
using Xunit;

namespace EditorCore.Tests;

public class UnicodeCatalogTests
{
    [Theory]
    [InlineData("u2026", 0x2026)]
    [InlineData("U+2026", 0x2026)]
    [InlineData("u+2026", 0x2026)]
    [InlineData("0x2026", 0x2026)]
    [InlineData("\\u2026", 0x2026)]
    [InlineData("2026", 0x2026)]
    [InlineData("u1f600", 0x1F600)]
    [InlineData("\\U0001F600", 0x1F600)]
    public void TryParseCodePoint_AcceptsCommonFormats(string input, int expected)
    {
        Assert.True(UnicodeCatalog.TryParseCodePoint(input, out var cp));
        Assert.Equal(expected, cp);
    }

    [Theory]
    [InlineData("")]
    [InlineData("cafe")]
    [InlineData("dash")]
    [InlineData("ellipsis")]
    [InlineData("uD800")]
    [InlineData("u110000")]
    [InlineData("123")]
    public void TryParseCodePoint_RejectsWordsAndInvalidPoints(string input)
    {
        Assert.False(UnicodeCatalog.TryParseCodePoint(input, out _));
    }

    [Fact]
    public void Search_FindsEllipsisByCodeKoreanEnglishAndChar()
    {
        Assert.Equal(0x2026, UnicodeCatalog.Search("u2026")[0].CodePoint);
        Assert.Equal(0x2026, UnicodeCatalog.Search("U+2026")[0].CodePoint);
        Assert.Contains(UnicodeCatalog.Search("말줄임표"), e => e.CodePoint == 0x2026);
        Assert.Contains(UnicodeCatalog.Search("ellipsis"), e => e.CodePoint == 0x2026);
        Assert.Equal(0x2026, UnicodeCatalog.Search("…")[0].CodePoint);
    }

    [Fact]
    public void Search_SynthesizesUnknownValidCodePoint()
    {
        var results = UnicodeCatalog.Search("u1f600");
        Assert.NotEmpty(results);
        Assert.Equal(0x1F600, results[0].CodePoint);
        Assert.Equal("😀", results[0].Char);
        Assert.Equal("U+1F600", results[0].Code);
    }

    [Fact]
    public void All_HasUniqueCodePoints()
    {
        var duplicates = UnicodeCatalog.All.GroupBy(e => e.CodePoint).Where(g => g.Count() > 1).ToList();
        Assert.Empty(duplicates);
    }
}
