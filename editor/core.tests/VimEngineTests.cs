using EditorCore;

/// Buffers are written with '|' at the caret. Keys are vim tokens; "<...>" is one token, any other char is one key.
/// In insert mode keys the engine doesn't take are typed into the buffer, like the host does.
public class VimEngineTests
{
    [Theory]
    // word motions
    [InlineData("|foo bar", "w", "foo |bar")]
    [InlineData("|foo.bar baz", "w", "foo|.bar baz")]
    [InlineData("|foo.bar baz", "W", "foo.bar |baz")]
    [InlineData("|a\n\nb", "w", "a\n|\nb")]
    [InlineData("foo |bar\nbaz", "w", "foo bar\n|baz")]
    [InlineData("foo b|ar", "b", "foo |bar")]
    [InlineData("foo.bar |baz", "b", "foo.|bar baz")]
    [InlineData("foo.bar |baz", "B", "|foo.bar baz")]
    [InlineData("|foo bar", "e", "fo|o bar")]
    [InlineData("|foo.bar baz", "E", "foo.ba|r baz")]
    [InlineData("|한글 단어", "w", "한글 |단어")]
    // line motions
    [InlineData("  a|bc", "0", "|  abc")]
    [InlineData("  a|bc", "^", "  |abc")]
    [InlineData("|abc\n", "$", "ab|c\n")]
    [InlineData("a\nb\n|c", "gg", "|a\nb\nc")]
    [InlineData("|a\nb\n  c", "G", "a\nb\n  |c")]
    [InlineData("abc|d\nx\nabcd", "jj", "abcd\nx\nabc|d")] // sticky column
    [InlineData("a|bc\nabcdef", "$j", "abc\nabcde|f")]
    [InlineData("a|bc", "l l l", "ab|c")]                  // never on the line break in normal mode
    // operators
    [InlineData("|foo bar", "dw", "|bar")]
    // text objects iw / aw
    [InlineData("foo b|ar baz", "diw", "foo | baz")]
    [InlineData("foo b|ar baz", "daw", "foo |baz")]
    [InlineData("foo bar b|az", "daw", "foo ba|r")]   // last word takes the leading blank
    [InlineData("foo b|ar baz", "ciwX<Esc>", "foo |X baz")]
    [InlineData("foo.b|ar baz", "diW", "| baz")]
    [InlineData("foo b|ar baz", "viwd", "foo | baz")]
    [InlineData("foo b|ar baz", "vawd", "foo |baz")]
    // brackets and quotes
    [InlineData("f(a, |b) x", "dib", "f(|) x")]
    [InlineData("f(a, |b) x", "dab", "f| x")]
    [InlineData("f(a, (|b)) x", "di(", "f(a, (|)) x")]
    [InlineData("f(|a, (b)) x", "da)", "f| x")]
    [InlineData("|f(a) x", "dib", "|f(a) x")]            // caret not inside a pair: nothing
    [InlineData("{ |a [b] }", "diB", "{|}")]
    [InlineData("x [|a] y", "ci]Q<Esc>", "x [|Q] y")]
    [InlineData("x <|a> y", "vi<d", "x <|> y")]
    [InlineData("{\n  |a\n}", "diB", "{\n|\n}")]
    [InlineData("s = \"a |b\" t", "di\"", "s = \"|\" t")]
    [InlineData("s = \"a b\" t|", "di\"", "s = \"a b\" t|")]
    [InlineData("s = |\"a b\" t", "da\"", "s = |t")]
    [InlineData("s = 'a |b'", "vi'd", "s = '|'")]
    [InlineData("x `a|b` y", "di`", "x `|` y")]
    [InlineData("x `a|b` y", "da`", "x |y")]
    // sentences, tags, paragraphs
    [InlineData("One. T|wo here. Three.", "dis", "One. | Three.")]
    [InlineData("One. T|wo here. Three.", "das", "One. |Three.")]
    [InlineData("One. Two. T|hree.", "das", "One. Two|.")]
    [InlineData("<a><b>x|y</b> z</a>", "dit", "<a><b>|</b> z</a>")]
    [InlineData("<a><b>x|y</b> z</a>", "dat", "<a>| z</a>")]
    [InlineData("<a><b>xy</b> |z</a>", "dit", "<a>|</a>")]
    [InlineData("a\n|b\n\nc", "dip", "|\nc")]
    [InlineData("a\n|b\n\nc", "dap", "|c")]
    [InlineData("a\n\nc\n|d", "dap", "|a")]   // last paragraph takes the blank line before it
    [InlineData("foo |bar\nbaz", "dw", "foo| \nbaz")]       // dw on the last word stays on its line
    [InlineData("|foo bar", "de", "| bar")]
    [InlineData("|foo bar", "cwX<Esc>", "|X bar")]          // cw changes to the word end
    [InlineData("a\n|b\nc", "dd", "a\n|c")]
    [InlineData("a\n|b", "dd", "|a")]
    [InlineData("a\n|b\nc", "dj", "|a")]
    [InlineData("a\n|b", "dj", "a\n|b")]                    // no line below: nothing happens
    [InlineData("a|bc d", "D", "|a")]
    [InlineData("a\n|\nb", "D", "a\n|\nb")]                 // D on an empty line keeps the line
    [InlineData("a|bc", "CX<Esc>", "a|X")]
    [InlineData("|ab", "x", "|b")]
    [InlineData("|ab", "rx", "|xb")]
    [InlineData("|a.b.c", "f.", "a|.b.c")]
    [InlineData("|a.b.c", "t.", "|a.b.c")]
    [InlineData("|ab.c", "t.", "a|b.c")]
    [InlineData("a.b|.c", "F.", "a|.b.c")]
    [InlineData("a.b|.c", "T.", "a.|b.c")]
    [InlineData("|a.b.c", "df.", "|b.c")]
    [InlineData("|a.b.c", "dt.", "|.b.c")]
    [InlineData("a.b|.c", "dF.", "a|.c")]
    [InlineData("|abc", "fz", "|abc")]
    [InlineData("|a.b.c.d", "f.;", "a.b|.c.d")]
    [InlineData("|a.b.c.d", "f.;;,", "a.b|.c.d")]
    [InlineData("|a.b.c.d", "t.;", "a.|b.c.d")]
    [InlineData("a.b.c|.d", "F.,", "a.b.c|.d")]
    [InlineData("|a.b.c.d", "d;", "|a.b.c.d")]
    [InlineData("|a.b.c.d", "f.d;", "a|c.d")]
    [InlineData("|가나다", "f다", "가나|다")]
    [InlineData("a|b", "r<Space>", "a| ")]
    [InlineData("|ab", "r<Esc>x", "|b")]
    [InlineData("a|b", "X", "|b")]
    [InlineData("|foo\nbar", "ccX<Esc>", "|X\nbar")]
    [InlineData("|ab", "gx", "|ab")]                        // g + unrelated key does nothing
    [InlineData("|ab", "d<Esc>x", "|b")]
    // put
    [InlineData("|a\nb", "yyp", "a\n|a\nb")]
    [InlineData("a\n|b", "yyp", "a\nb\n|b")]
    [InlineData("a\n|b", "yyP", "a\n|b\nb")]
    [InlineData("|ab", "xp", "b|a")]
    [InlineData("|ab cd", "ywwP", "ab ab| cd")]
    // insert entries
    [InlineData("|ab", "iX<Esc>", "|Xab")]
    [InlineData("|ab", "aX<Esc>", "a|Xb")]
    [InlineData("  a|b", "IX<Esc>", "  |Xab")]
    [InlineData("|ab", "AX<Esc>", "ab|X")]
    [InlineData("|a\nb", "oX<Esc>", "a\n|X\nb")]
    [InlineData("a\n|b", "OX<Esc>", "a\n|X\nb")]
    [InlineData("a|b\nc", "OX<Esc>", "|X\nab\nc")]
    // join
    [InlineData("|a\n  b", "J", "a| b")]
    [InlineData("|a \nb", "J", "a |b")]
    [InlineData("|\nb", "J", "|b")]
    // visual
    [InlineData("|abc def", "vld", "|c def")]
    [InlineData("a\n|b\nc", "Vjd", "|a")]
    [InlineData("|abc", "vly$p", "abca|b")]
    [InlineData("ab|c", "vhhd", "|")]
    [InlineData("a|bc", "vlohd", "|")]
    [InlineData("|abc", "v<Esc>x", "|bc")]
    // undo
    [InlineData("|a", "ixyz<Esc>u", "|a")]
    [InlineData("|a\nb", "ddu<C-r>", "|b")]
    // hop (leader = Space): targets exclude the caret, closest first, labelled e, t, o, ...
    [InlineData("|aa bb cc", "<Space>Wt", "aa bb |cc")]
    [InlineData("|aa bb cc", "<Space>We", "aa |bb cc")]
    [InlineData("aa bb |cc", "<Space>We", "aa |bb cc")]       // closest gets the first label
    [InlineData("|aa bb cc", "d<Space>Wt", "|cc")]
    [InlineData("|aa bb cc", "v<Space>Wtd", "|c")]
    [InlineData("|aa bb cc", "<Space>Wm", "|aa bb cc")]       // m is no label: cancelled
    [InlineData("|aa bb", "<Space>W", "aa |bb")]              // a single target jumps at once
    [InlineData("|aa bb\ncc dd", "<Space>w", "aa |bb\ncc dd")] // w: caret line only
    [InlineData("|a\n  b\nc", "<Space>le", "a\n  |b\nc")]      // l: first non-blank of each line
    [InlineData("|a\n  b\nc", "<Space>lt", "a\n  b\n|c")]
    [InlineData("|xfoo foo", "<Space>Pfoo<CR>t", "xfoo |foo")]
    [InlineData("|foo bar foo", "<Space>Pfox<BS>o<CR>", "foo bar |foo")]
    [InlineData("|foo foo", "<Space>Pfoo<Esc>x", "|oo foo")] // Esc leaves the prompt
    [InlineData("|ab", "<Space>x", "|ab")]                    // leader + unmapped key does nothing
    public void Keys(string before, string keys, string after)
    {
        var (buffer, engine) = Create(before);
        Feed(buffer, engine, keys);
        Assert.Equal(after, Show(buffer));
    }

    [Theory]
    [InlineData("|foo bar", "<Space>yw", "foo ")]
    [InlineData("|foo bar", "\"+yw", "foo ")]
    [InlineData("|foo\nbar", "<Space>yy", "foo\n")]
    [InlineData("|foo bar", "vee<Space>y", "foo bar")]
    [InlineData("|foo bar", "\"+dw", "foo ")]
    public void ClipboardWrite(string before, string keys, string clipboard)
    {
        var (buffer, engine) = Create(before);
        string? got = null;
        engine.ClipboardWrite += t => got = t;
        Feed(buffer, engine, keys);
        Assert.Equal(clipboard, got);
    }

    [Fact]
    public void PlainYankStaysOffTheClipboard()
    {
        var (buffer, engine) = Create("|foo bar");
        var wrote = false;
        engine.ClipboardWrite += _ => wrote = true;
        Feed(buffer, engine, "yw\"+");
        Feed(buffer, engine, "l");  // "+ then a motion drops the prefix
        Feed(buffer, engine, "yw");
        Assert.False(wrote);
    }

    [Theory]
    [InlineData("|ab", "<Space>p", "x", "a|xb")]
    [InlineData("a|b", "\"+P", "x", "a|xb")]
    [InlineData("|a\nb", "\"+p", "x\n", "a\n|x\nb")]
    public void ClipboardPaste(string before, string keys, string clip, string after)
    {
        var (buffer, engine) = Create(before);
        bool? asked = null;
        engine.PasteRequested += a => asked = a;
        Feed(buffer, engine, keys);
        Assert.NotNull(asked);
        engine.PasteText(clip, asked!.Value);
        Assert.Equal(after, Show(buffer));
    }

    [Fact]
    public void HostLeaderSequences()
    {
        var (buffer, engine) = Create("|ab cd");
        engine.HostLeaderSequences.UnionWith(["ff", "fb"]);
        var raised = new List<string>();
        engine.LeaderCommand += raised.Add;
        Feed(buffer, engine, "<Space>f");
        Assert.Equal("<leader>f", engine.Pending);
        Feed(buffer, engine, "f<Space>fb<Space>fx<Space>W");
        Assert.Equal(["ff", "fb"], raised);   // <leader>fx is no sequence: dropped
        Assert.Equal("", engine.Pending);
        Assert.Equal("ab |cd", Show(buffer));  // <leader>W still hops (single target)
    }

    [Fact]
    public void JkUseScreenRowsWhenTheHostHasThem()
    {
        // One long line "abcdefgh" wrapped every 4 chars on screen: j goes 1 → 5, k back.
        var (buffer, engine) = Create("a|bcdefgh\nxy");
        buffer.Rows = (offset, dir) => Math.Clamp(offset + 4 * dir, 0, 7);
        Feed(buffer, engine, "j");
        Assert.Equal("abcde|fgh\nxy", Show(buffer));
        Feed(buffer, engine, "k");
        Assert.Equal("a|bcdefgh\nxy", Show(buffer));
        Feed(buffer, engine, "dj"); // an operator stays linewise over text lines
        Assert.Equal("|", Show(buffer));
    }

    [Fact]
    public void CtrlDuMoveByTheHostsHalfPage()
    {
        var (buffer, engine) = Create("|a\nb\nc\nd\ne");
        buffer.HalfPages = (offset, dir) => Math.Clamp(offset + 4 * dir, 0, 8);
        Feed(buffer, engine, "<C-d>");
        Assert.Equal("a\nb\n|c\nd\ne", Show(buffer));
        Feed(buffer, engine, "<C-u>");
        Assert.Equal("|a\nb\nc\nd\ne", Show(buffer));
        Feed(buffer, engine, "d<C-d>x"); // d + Ctrl+D is not supported: the operator is dropped, x still works
        Assert.Equal("|\nb\nc\nd\ne", Show(buffer));
    }

    [Fact]
    public void ZzZtZbAlignViewportWithoutMovingCaretColumn()
    {
        var (buffer, engine) = Create("  abc|d\nx\nabcd");
        Feed(buffer, engine, "z");
        Assert.Equal("z", engine.Pending);
        Feed(buffer, engine, "z");
        Assert.Equal("", engine.Pending);
        Assert.Equal([VimScroll.Center], buffer.Scrolls);
        Assert.Equal("  abc|d\nx\nabcd", Show(buffer));

        // Sticky column survives zz across a shorter line.
        Feed(buffer, engine, "jzzj");
        Assert.Equal("  abcd\nx\nabc|d", Show(buffer));
        Assert.Equal([VimScroll.Center, VimScroll.Center], buffer.Scrolls);

        // zt / zb in visual mode keep the selection; zx / z<Esc> / dz do not scroll.
        buffer.Scrolls.Clear();
        Feed(buffer, engine, "vhztzb");
        Assert.Equal(VimMode.Visual, engine.Mode);
        Assert.Equal([VimScroll.Top, VimScroll.Bottom], buffer.Scrolls);
        Feed(buffer, engine, "<Esc>zxz<Esc>dzx");
        Assert.Equal([VimScroll.Top, VimScroll.Bottom], buffer.Scrolls);
        Assert.Equal("  abcd\nx\nab|d", Show(buffer)); // dz cancelled d, then x deleted 'c'
    }

    [Theory]
    [InlineData("  ab|c", "z.", "  |abc", VimScroll.Center)]
    [InlineData("  ab|c", "z<CR>", "  |abc", VimScroll.Top)]
    [InlineData("  ab|c", "z-", "  |abc", VimScroll.Bottom)]
    public void ZScrollFirstNonBlankVariants(string before, string keys, string after, VimScroll expected)
    {
        var (buffer, engine) = Create(before);
        Feed(buffer, engine, keys);
        Assert.Equal(after, Show(buffer));
        Assert.Equal([expected], buffer.Scrolls);
    }

    [Fact]
    public void HopSkipsHiddenOffsets()
    {
        var (buffer, engine) = Create("|aa bb cc");
        engine.IsHidden = p => p is >= 3 and < 5; // "bb" is concealed
        Feed(buffer, engine, "<Space>W");          // only "cc" is left: jumps at once
        Assert.Equal("aa bb |cc", Show(buffer));
    }

    [Fact]
    public void ModesAndRegister()
    {
        var (buffer, engine) = Create("|ab\ncd");
        Feed(buffer, engine, "V");
        Assert.Equal(VimMode.VisualLine, engine.Mode);
        Assert.Equal((0, 3), buffer.Selection);
        Feed(buffer, engine, "y");
        Assert.Equal(VimMode.Normal, engine.Mode);
        Assert.Equal(("ab\n", true), engine.Register);
        Assert.Equal((0, 0), buffer.Selection);
        Feed(buffer, engine, "i");
        Assert.False(engine.Handle("q")); // insert mode leaves typing to the host
    }

    [Theory]
    [InlineData(3)]
    [InlineData(23)]
    [InlineData(24)]
    [InlineData(30)]
    [InlineData(600)]
    public void HopLabelsArePrefixFreeAndShortestFirst(int n)
    {
        var labels = VimEngine.HopLabels(n);
        Assert.Equal(n, labels.Distinct().Count());
        Assert.DoesNotContain(labels, a => labels.Any(b => b != a && b.StartsWith(a, StringComparison.Ordinal)));
        Assert.Equal(labels.OrderBy(l => l.Length), labels); // stable: lengths never decrease
        Assert.Equal(n <= 23 ? 1 : n <= 23 * 23 ? 2 : 3, labels.Max(l => l.Length));
    }

    [Fact]
    public void HopLabelsStartWithTheConfigKeys() => Assert.Equal(["e", "t", "o"], VimEngine.HopLabels(3));

    [Theory]
    [InlineData("|foo bar foo", "/foo<CR>", 8)]       // forward from the caret
    [InlineData("|foo bar foo", "/foo<CR>n", 0)]      // n wraps around
    [InlineData("foo bar |foo", "?foo<CR>", 0)]       // backward
    [InlineData("foo bar |foo", "?foo<CR>N", 8)]      // N reverses: forward again
    [InlineData("|Foo foo", "/foo<CR>", 4)]           // smartcase: lowercase pattern ignores case
    [InlineData("|foo Foo Foo", "/Foo<CR>", 4)]       // uppercase pattern is exact
    [InlineData("|abc", "/zzz<CR>", 0)]               // no match: caret stays
    public void Search(string text, string keys, int caret)
    {
        var (buffer, engine) = Create(text);
        foreach (var part in keys.Split("<CR>", StringSplitOptions.RemoveEmptyEntries))
            if (part[0] is '/' or '?') engine.Search(part[1..], part[0] == '/');
            else Feed(buffer, engine, part);
        Assert.Equal(caret, buffer.Caret);
    }

    static (StringVimBuffer, VimEngine) Create(string text)
    {
        var buffer = new StringVimBuffer(text.Replace("|", ""), text.IndexOf('|'));
        return (buffer, new VimEngine(buffer));
    }

    static void Feed(StringVimBuffer buffer, VimEngine engine, string keys)
    {
        for (var i = 0; i < keys.Length; i++)
        {
            string key;
            if (keys[i] == '<' && keys.IndexOf('>', i) is var end and > 0)
            {
                key = keys[i..(end + 1)];
                i = end;
            }
            else if (keys[i] == ' ') continue;
            else key = keys[i].ToString();
            if (!engine.Handle(key) && engine.Mode == VimMode.Insert)
            {
                buffer.Replace(buffer.Caret, 0, key);
                buffer.Caret += key.Length;
            }
        }
    }

    static string Show(StringVimBuffer b) => b.Text.Insert(b.Caret, "|");

    [Fact]
    public void VisualModeAllowsLeaderSequencesStartingWithA()
    {
        var (buf, vim) = Create("|hello world");
        vim.HostLeaderSequences.UnionWith(["aa", "ae"]);
        string? fired = null;
        vim.LeaderCommand += s => fired = s;
        Feed(buf, vim, "ve<Space>ae");
        Assert.Equal("ae", fired);
        Assert.Equal(VimMode.Visual, vim.Mode);
    }
}

/// String-backed IVimBuffer with snapshot undo; everything is visible.
sealed class StringVimBuffer(string text, int caret) : IVimBuffer
{
    readonly Stack<(string Text, int Caret)> _undo = new(), _redo = new();
    int _depth;

    public string Text { get; private set; } = text;
    public int Caret { get; set; } = caret;
    public (int Start, int End) Selection { get; private set; }
    public (int Start, int End) Visible => (0, Text.Length);
    /// Stand-ins for the host's screen geometry; null = not supported (the interface default).
    public Func<int, int, int?>? Rows, HalfPages;
    public List<VimScroll> Scrolls { get; } = [];
    public int? ScreenRow(int offset, int dir) => Rows?.Invoke(offset, dir);
    public int? HalfPage(int offset, int dir) => HalfPages?.Invoke(offset, dir);
    public void ScrollLine(VimScroll place) => Scrolls.Add(place);

    public void Replace(int offset, int length, string text)
    {
        if (_depth == 0) Snapshot();
        Text = Text.Remove(offset, length).Insert(offset, text);
    }

    public void Select(int start, int end) => Selection = start == end ? (0, 0) : (start, end);

    public void BeginUndoGroup()
    {
        if (_depth++ == 0) Snapshot();
    }

    public void EndUndoGroup() => _depth--;

    public int? Undo() => Swap(_undo, _redo);
    public int? Redo() => Swap(_redo, _undo);

    void Snapshot()
    {
        _undo.Push((Text, Caret));
        _redo.Clear();
    }

    int? Swap(Stack<(string Text, int Caret)> from, Stack<(string Text, int Caret)> to)
    {
        if (from.Count == 0) return null;
        to.Push((Text, Caret));
        (Text, var c) = from.Pop();
        return c;
    }
}
