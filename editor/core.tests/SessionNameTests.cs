using EditorCore;
using Xunit;

public class SessionNameTests
{
    [Theory]
    [InlineData("work")]
    [InlineData("last")]
    [InlineData("글쓰기 2026")]
    [InlineData("a.b")]
    public void AcceptsPlainNames(string name) => Assert.True(SessionName.IsValid(name));

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" work")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("a:b")]
    [InlineData("a?b")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a\tb")]
    public void RejectsNamesThatAreNotFileNames(string name) => Assert.False(SessionName.IsValid(name));

    [Fact]
    public void LimitsLength()
    {
        Assert.True(SessionName.IsValid(new string('a', SessionName.MaxLength)));
        Assert.False(SessionName.IsValid(new string('a', SessionName.MaxLength + 1)));
    }
}
