using EditorCore;

public class VimKeyTests
{
    [Theory]
    [InlineData('h', false, false, false, "h")]
    [InlineData('g', true, false, false, "G")]
    [InlineData('$', true, false, false, "$")]   // typed symbol arrives already shifted
    [InlineData('r', false, true, false, "<C-r>")]
    [InlineData('R', true, true, false, "<C-r>")]
    [InlineData('[', false, true, false, VimKey.Esc)]
    [InlineData('1', false, true, false, null)]
    [InlineData('c', false, false, true, null)]  // Cmd+C stays an OS shortcut
    [InlineData('c', false, true, true, null)]
    public void FromChord(char c, bool shift, bool ctrl, bool meta, string? expected) =>
        Assert.Equal(expected, VimKey.FromChord(c, shift, ctrl, meta));
}
