using EditorCore;

public class VimKeyTests
{
    [Theory]
    [InlineData('h', false, false, false, "h")]
    [InlineData('g', true, false, false, "G")]
    [InlineData('$', true, false, false, "$")]   // typed symbol arrives already shifted
    [InlineData('4', true, false, false, "$")]   // physical Shift+4
    [InlineData('6', true, false, false, "^")]
    [InlineData('0', false, false, false, "0")]
    [InlineData(' ', false, false, false, VimKey.Space)]
    [InlineData('r', false, true, false, "<C-r>")]
    [InlineData('R', true, true, false, "<C-r>")]
    [InlineData('[', false, true, false, VimKey.Esc)]
    [InlineData('1', false, true, false, null)]
    [InlineData('c', false, false, true, null)]  // Cmd+C stays an OS shortcut
    [InlineData('c', false, true, true, null)]
    public void FromChord(char c, bool shift, bool ctrl, bool meta, string? expected) =>
        Assert.Equal(expected, VimKey.FromChord(c, shift, ctrl, meta));
}
