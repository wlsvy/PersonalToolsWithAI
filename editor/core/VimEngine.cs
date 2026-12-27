namespace EditorCore;

public enum VimMode { Normal, Insert, Visual, VisualLine }

/// Minimal vim: motions, operators (d c y) over motions, insert entries, put, join, undo, visual, and hop
/// (hop.nvim, mapped like the user's nvim config). Commands are "operator + motion" so counts / text objects can slot in later.
/// Feed it vim tokens (VimKey); in insert mode only Esc is taken and everything else returns false for the host to type.
public sealed class VimEngine(IVimBuffer buffer)
{
    readonly record struct Motion(int Target, bool Linewise = false, bool Inclusive = false, int? Want = null)
    {
        public static readonly Motion Fail = new(-1);
    }

    /// What a hop labels: <leader>W words on screen, <leader>w words on the caret line,
    /// <leader>l each line's first non-blank, <leader>P matches of a typed pattern.
    enum HopKind { Words, LineWords, Lines, Pattern }

    // Same keys as the user's hop.nvim config (neovimConfig/lua/plugins/hop.lua).
    const string HopKeys = "etovxqpdygfblzhckisuran";

    string _t = ""; // buffer.Text, refreshed per key and after each edit
    char? _op;      // pending operator d / c / y
    bool _g;        // pending g prefix
    bool _z;        // pending z prefix (zz / zt / zb / z. / z<CR> / z-)
    char? _find;    // pending f F t T: the next key is the char to find on the line
    (char Kind, char Ch)? _lastFind; // for ; and ,
    bool _quote;    // pending " (register prefix; only "+ is known)
    bool _clip;     // "+ or <Space>y typed: the next yank / delete goes to the system clipboard, or the next put comes from it
    bool _clipJustSet;
    bool _replace;  // pending r: the next key replaces the char under the caret
    char? _obj;     // pending text-object prefix: 'i' or 'a' (after an operator or in visual)
    string? _leader; // keys typed after <leader> (Space); null = no leader pending
    int _anchor;    // visual start
    int? _want;     // sticky column for j/k (int.MaxValue after $); null = the caret's column
    List<(string Label, int Offset)>? _hop;

    public VimMode Mode { get; private set; }
    public (string Text, bool Linewise) Register { get; private set; } = ("", false);
    /// Hop labels on screen (null when not hopping) and what has been typed of them.
    public IReadOnlyList<(string Label, int Offset)>? Hop => _hop;
    public string HopTyped { get; private set; } = "";
    /// Leader sequences the host handles (e.g. "ff" for <leader>ff); a typed match raises LeaderCommand.
    public ISet<string> HostLeaderSequences { get; } = new HashSet<string>(StringComparer.Ordinal);
    public event Action<string>? LeaderCommand;
    /// A "+ / <Space>y yank or delete: the host puts this text on the system clipboard.
    public event Action<string>? ClipboardWrite;
    /// "+p / "+P / <Space>p: the host reads the clipboard (async) and calls PasteText. The flag is "after the caret".
    public event Action<bool>? PasteRequested;
    /// Offsets the host does not draw (concealed text); hop never puts a label there.
    public Func<int, bool>? IsHidden { get; set; }
    /// The pattern being typed after <leader>P (null when not prompting).
    public string? Prompt { get; private set; }
    /// / (true) or ? (false) was typed: the host asks for the text (a real text box, so the IME works) and calls Search.
    public event Action<bool>? SearchRequested;
    /// What the host's search box holds right now; shown as highlights while typing.
    public string? SearchPreview { get; set; }
    /// The last searched text (n / N repeat it) and whether its matches are shown.
    public string? SearchLast { get; private set; }
    public bool SearchShown { get; private set; }
    bool _searchForward = true;
    /// Text to highlight: what is being typed after / or ?, else the last search while shown.
    public string? Highlight => SearchPreview is { Length: > 0 } p ? p : SearchShown ? SearchLast : null;

    /// Runs a search from the host's box: moves like a motion (so `d/x` works). Empty pattern repeats the last one.
    public void Search(string pattern, bool forward)
    {
        _t = buffer.Text;
        if (pattern != "") SearchLast = pattern;
        _searchForward = forward;
        if (SearchLast == null) _op = null;
        else Apply(SearchMotion(true));
        Changed?.Invoke();
    }

    /// The host closed its search box without searching.
    public void CancelSearch() { _op = null; Changed?.Invoke(); }

    /// Offset of the next match of pattern from `from` (wrapping around), or -1. Ignores case unless the pattern has an uppercase letter.
    public static int FindMatch(string text, string pattern, int from, bool forward)
    {
        if (pattern == "") return -1;
        var cmp = pattern.Any(char.IsUpper) ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var t = text.AsSpan();
        if (forward)
        {
            var start = Math.Min(from + 1, text.Length);
            var i = t[start..].IndexOf(pattern, cmp);
            if (i >= 0) return start + i;
            return t.IndexOf(pattern, cmp);
        }
        var j = t[..Math.Min(from, text.Length)].LastIndexOf(pattern, cmp);
        return j >= 0 ? j : t.LastIndexOf(pattern, cmp);
    }

    Motion SearchMotion(bool sameDirection)
    {
        SearchShown = true;
        return new Motion(FindMatch(_t, SearchLast!, buffer.Caret, _searchForward == sameDirection));
    }
    /// Pending keys for the status line, e.g. "d", "g", "d<leader>".
    public string Pending => $"{_op}{(_g ? "g" : "")}{(_z ? "z" : "")}{(_replace ? "r" : "")}{_find}{(_quote ? "\"" : "")}{(_clip && _op == null ? "\"+" : "")}{(_leader is { } l ? "<leader>" + l : "")}";

    /// Raised after every handled key (mode, selection, hop or pending keys may have changed).
    public event Action? Changed;

    /// Puts clipboard text like p (after) / P; text ending in a line break is put linewise. The register stays untouched.
    public void PasteText(string text, bool after)
    {
        _t = buffer.Text;
        text = text.Replace("\r\n", "\n");
        if (text != "" && Mode == VimMode.Normal) Put(after, (text, text.EndsWith('\n')));
        Changed?.Invoke();
    }

    public bool Handle(string key)
    {
        _t = buffer.Text;
        var handled = Mode == VimMode.Insert ? InsertKey(key)
            : Prompt != null ? PromptKey(key)
            : _hop != null ? HopKey(key)
            : Command(key);
        if (!_clipJustSet && _op == null) _clip = false; // the clipboard prefix only lives until the command it was typed for
        _clipJustSet = false;
        if (handled) Changed?.Invoke();
        return handled;
    }

    bool InsertKey(string key)
    {
        if (key != VimKey.Esc) return false;
        buffer.EndUndoGroup();
        _t = buffer.Text;
        var c = buffer.Caret;
        Mode = VimMode.Normal;
        MoveTo(c > LineStart(c) ? c - 1 : c); // vim steps back one char when leaving insert
        return true;
    }

    bool Command(string key)
    {
        if (key == VimKey.Esc)
        {
            if (Pending == "") SearchShown = false;
            ClearPending();
            if (Mode != VimMode.Normal) ExitVisual();
            return true;
        }
        if (_replace)
        {
            _replace = false;
            ReplaceChar(key);
            return true;
        }
        if (_quote)
        {
            _quote = false;
            if (key == "+") _clip = _clipJustSet = true;
            return true;
        }
        if (_find is { } fk)
        {
            _find = null;
            var ch = key == VimKey.Space ? " " : key.Length == 1 ? key : null;
            if (ch == null) _op = null;
            else
            {
                _lastFind = (fk, ch[0]);
                Apply(FindMotion(fk, ch[0]));
            }
            return true;
        }
        if (_g)
        {
            _g = false;
            if (key == "g") Apply(new Motion(FirstNonBlank(0), Linewise: true));
            else _op = null;
            return true;
        }
        if (_z)
        {
            _z = false;
            var (place, firstNonBlank) = key switch
            {
                "z" => ((VimScroll?)VimScroll.Center, false),
                "t" => (VimScroll.Top, false),
                "b" => (VimScroll.Bottom, false),
                "." => (VimScroll.Center, true),
                VimKey.Enter => (VimScroll.Top, true),
                "-" => (VimScroll.Bottom, true),
                _ => (null, false),
            };
            if (place is { } p)
            {
                if (firstNonBlank)
                {
                    MoveTo(FirstNonBlank(buffer.Caret));
                    if (Mode != VimMode.Normal) ShowSelection();
                }
                buffer.ScrollLine(p);
            }
            return true;
        }
        if (_obj is { } kind)
        {
            _obj = null;
            if (key == "p")
            {
                if (ParagraphObject(buffer.Caret, kind == 'a') is var (ls, le))
                {
                    if (_op is { } po)
                    {
                        _op = null;
                        Operate(po, ls, new Motion(le, Linewise: true));
                    }
                    else // vip enters linewise visual
                    {
                        _anchor = ls;
                        buffer.Caret = le;
                        SetVisual(VimMode.VisualLine);
                    }
                }
                else _op = null;
                return true;
            }
            var around = kind == 'a';
            var range = key switch
            {
                "w" or "W" => WordObject(buffer.Caret, key == "W", around),
                "s" => SentenceObject(buffer.Caret, around),
                "t" => TagObject(buffer.Caret, around),
                _ => PairObject(buffer.Caret, key, around),
            };
            if (range is var (s, e))
            {
                if (_op is { } o)
                {
                    _op = null;
                    Operate(o, s, new Motion(e, Inclusive: true));
                }
                else
                {
                    _anchor = s;
                    buffer.Caret = e;
                    ShowSelection();
                }
            }
            else _op = null; // unknown object: cancel like vim
            return true;
        }
        if (_leader == null && (_op != null || Mode is VimMode.Visual) && key is "i" or "a")
        {
            _obj = key[0];
            return true;
        }
        if (_leader is { } typed)
        {
            var seq = typed + key;
            _leader = null;
            switch (seq)
            {
                case "W": StartHop(HopKind.Words); return true;
                case "w": StartHop(HopKind.LineWords); return true;
                case "l": StartHop(HopKind.Lines); return true;
                case "P": Prompt = ""; return true;
                case "y" when _op == null && Mode == VimMode.Normal:
                    _op = 'y';
                    _clip = _clipJustSet = true;
                    return true;
                case "y" when _op == null:
                    _clip = true;
                    VisualOperate('y');
                    return true;
                case "p" when _op == null && Mode == VimMode.Normal:
                    PasteRequested?.Invoke(true);
                    return true;
            }
            if (HostLeaderSequences.Contains(seq))
            {
                _op = null;
                LeaderCommand?.Invoke(seq);
            }
            else if (HostLeaderSequences.Any(s => s.StartsWith(seq, StringComparison.Ordinal))) _leader = seq; // wait for more
            else _op = null;
            return true;
        }
        // cw / cW on a word change to its end, like ce (vim's documented special case).
        if (_op == 'c' && key is "w" or "W" && Cls(buffer.Caret, false) != 0) key = key == "w" ? "e" : "E";
        if (key == "\"" && _op == null)
        {
            _quote = true;
            return true;
        }
        if (key is "f" or "F" or "t" or "T")
        {
            _find = key[0];
            return true;
        }
        if (key is ";" or "," && _lastFind is var (lk, lc))
        {
            if (key == ",") lk = char.IsUpper(lk) ? char.ToLower(lk) : char.ToUpper(lk);
            Apply(FindMotion(lk, lc, repeat: true));
            return true;
        }
        if (key is "/" or "?")
        {
            SearchRequested?.Invoke(key == "/");
            return true;
        }
        if (key is "n" or "N" && SearchLast != null)
        {
            Apply(SearchMotion(key == "n"));
            return true;
        }
        if (MotionFor(key) is { } m)
        {
            Apply(m);
            return true;
        }
        switch (key)
        {
            case "g": _g = true; return true;
            case "z" when _op == null: _z = true; return true;
            case VimKey.Space: _leader = ""; return true;
        }
        if (_op is { } op)
        {
            _op = null;
            if (key.Length == 1 && key[0] == op) Operate(op, buffer.Caret, new Motion(buffer.Caret, Linewise: true)); // dd cc yy
            return true;
        }
        if (Mode == VimMode.Normal) NormalKey(key);
        else VisualKey(key);
        return true; // unmapped keys do nothing
    }

    void NormalKey(string key)
    {
        var c = buffer.Caret;
        switch (key)
        {
            case "i": StartInsert(c); break;
            case "a": StartInsert(c < LineEnd(c) ? c + 1 : c); break;
            case "I": StartInsert(FirstNonBlank(c)); break;
            case "A": StartInsert(LineEnd(c)); break;
            case "o":
                var le = LineEnd(c);
                buffer.BeginUndoGroup();
                Edit(le, 0, "\n");
                StartInsert(le + 1, groupOpen: true);
                break;
            case "O":
                var ls = LineStart(c);
                buffer.BeginUndoGroup();
                Edit(ls, 0, "\n");
                StartInsert(ls, groupOpen: true);
                break;
            case "r": _replace = LineEnd(c) > c; break;
            case "x": if (LineEnd(c) > c) Operate('d', c, new Motion(c, Inclusive: true)); break;
            case "X": if (c > LineStart(c)) Operate('d', c, new Motion(c - 1)); break;
            case "D": Operate('d', c, Dollar(c)); break;
            case "C": Operate('c', c, Dollar(c)); break;
            case "d" or "c" or "y": _op = key[0]; break;
            case "p" or "P" when _clip:
                _clip = false;
                PasteRequested?.Invoke(key == "p");
                break;
            case "p": Put(after: true); break;
            case "P": Put(after: false); break;
            case "J": Join(); break;
            case "u": AfterUndo(buffer.Undo()); break;
            case "<C-r>": AfterUndo(buffer.Redo()); break;
            case "v": StartVisual(VimMode.Visual); break;
            case "V": StartVisual(VimMode.VisualLine); break;
        }
    }

    void VisualKey(string key)
    {
        switch (key)
        {
            case "v": if (Mode == VimMode.Visual) ExitVisual(); else SetVisual(VimMode.Visual); break;
            case "V": if (Mode == VimMode.VisualLine) ExitVisual(); else SetVisual(VimMode.VisualLine); break;
            case "o":
                (_anchor, buffer.Caret) = (buffer.Caret, _anchor);
                ShowSelection();
                break;
            case "d" or "x": VisualOperate('d'); break;
            case "y": VisualOperate('y'); break;
            case "c": VisualOperate('c'); break;
        }
    }

    // ---- motions

    Motion? MotionFor(string key)
    {
        var c = buffer.Caret;
        return key switch
        {
            "h" => new Motion(Math.Max(LineStart(c), c - 1)),
            "l" => new Motion(Math.Min(c + 1, LineEnd(c))),
            // The user's nvim maps j / k to gj / gk (no counts here): screen rows when wrapped, text lines otherwise.
            // With an operator (dj, yk) they stay linewise over text lines, as in vim.
            "j" => _op == null && buffer.ScreenRow(c, 1) is { } down ? new Motion(down) : Vertical(c, 1),
            "k" => _op == null && buffer.ScreenRow(c, -1) is { } up ? new Motion(up) : Vertical(c, -1),
            "<C-d>" when _op == null => buffer.HalfPage(c, 1) is { } t ? new Motion(t) : null,
            "<C-u>" when _op == null => buffer.HalfPage(c, -1) is { } t ? new Motion(t) : null,
            "w" => new Motion(WordForward(c, false)),
            "W" => new Motion(WordForward(c, true)),
            "b" => new Motion(WordBackward(c, false)),
            "B" => new Motion(WordBackward(c, true)),
            "e" => new Motion(WordEnd(c, false), Inclusive: true),
            "E" => new Motion(WordEnd(c, true), Inclusive: true),
            "0" => new Motion(LineStart(c)),
            "^" => new Motion(FirstNonBlank(c)),
            "$" => Dollar(c),
            "G" => new Motion(FirstNonBlank(LineStart(_t.Length)), Linewise: true),
            _ => null,
        };
    }

    /// f F t T within the caret's line. f/t are inclusive; t stops before the char, T after it.
    /// repeat (; ,): t/T skip a match right next to the caret, so the repeat moves on instead of staying put.
    Motion FindMotion(char kind, char ch, bool repeat = false)
    {
        int c = buffer.Caret, ls = LineStart(c), le = LineEnd(c);
        var skip = repeat && kind is 't' or 'T' ? 1 : 0;
        if (kind is 'f' or 't')
        {
            var from = c + 1 + skip;
            var i = from < le ? _t.IndexOf(ch, from, le - from) : -1;
            return i < 0 ? Motion.Fail : new Motion(kind == 'f' ? i : i - 1, Inclusive: true);
        }
        var j = c - skip > ls ? _t.LastIndexOf(ch, c - 1 - skip, c - ls - skip) : -1;
        return j < 0 ? Motion.Fail : new Motion(kind == 'F' ? j : j + 1);
    }

    Motion Vertical(int c, int dir)
    {
        var target = dir > 0 ? LineEnd(c) + 1 : LineStart(c) - 1;
        if (target < 0 || target > _t.Length) return Motion.Fail;
        var want = _want ?? c - LineStart(c);
        var ls = LineStart(target);
        var len = LineEnd(target) - ls;
        return new Motion(ls + Math.Min(want, Math.Max(0, len - 1)), Linewise: true, Want: want);
    }

    /// $ is inclusive on the last char; on an empty line it covers nothing (so D there keeps the line break).
    Motion Dollar(int c) =>
        LineEnd(c) > LineStart(c) ? new Motion(LineEnd(c) - 1, Inclusive: true, Want: int.MaxValue) : new Motion(c, Want: int.MaxValue);

    /// 0 = blank, 1 = word (letters incl. Hangul, digits, _), 2 = punctuation. big (W/B/E): any non-blank is 1.
    int Cls(int p, bool big) => p >= _t.Length ? 0 : _t[p] switch
    {
        ' ' or '\t' or '\n' or '\r' => 0,
        var ch => big || char.IsLetterOrDigit(ch) || ch == '_' ? 1 : 2,
    };

    bool IsEmptyLine(int p) => p < _t.Length ? _t[p] == '\n' && p == LineStart(p) : p == LineStart(p);

    int WordForward(int p, bool big)
    {
        var start = Cls(p, big);
        if (start != 0) while (p < _t.Length && Cls(p, big) == start) p++;
        // Skip blanks; an empty line counts as a word.
        while (p < _t.Length && Cls(p, big) == 0)
        {
            p++;
            if (p < _t.Length && IsEmptyLine(p)) break;
        }
        return p;
    }

    int WordBackward(int p, bool big)
    {
        if (p == 0) return 0;
        p--;
        while (p > 0 && Cls(p, big) == 0 && !IsEmptyLine(p)) p--;
        var cls = Cls(p, big);
        if (cls != 0) while (p > 0 && Cls(p - 1, big) == cls) p--;
        return p;
    }

    /// iw / aw (big = iW / aW): inclusive [start, end] of the run under p; aw adds trailing blanks
    /// (leading ones when there are none, or when p is on blanks and a word follows is the trailing case).
    /// ponytail: no counts, and `aw` on the last word of a line only takes leading blanks on that line.
    (int, int)? WordObject(int p, bool big, bool around)
    {
        if (_t.Length == 0 || p >= _t.Length || _t[p] == '\n') return null;
        var cls = Cls(p, big);
        int s = p, e = p;
        while (s > LineStart(p) && Cls(s - 1, big) == cls) s--;
        while (e + 1 < LineEnd(p) && Cls(e + 1, big) == cls) e++;
        if (!around) return (s, e);
        var end = LineEnd(p);
        if (cls == 0) // aw on blanks: blanks plus the following word
        {
            if (e + 1 >= end) return (s, e);
            var c2 = Cls(e + 1, big);
            e++;
            while (e + 1 < end && Cls(e + 1, big) == c2) e++;
            return (s, e);
        }
        if (e + 1 < end && Cls(e + 1, big) == 0)
        {
            while (e + 1 < end && Cls(e + 1, big) == 0) e++;
        }
        else
        {
            while (s > LineStart(p) && Cls(s - 1, big) == 0) s--;
        }
        return (s, e);
    }

    /// i/a with b ( ) B { } [ ] < > (nesting-aware, across lines) or " ' ` (same line). Inclusive [start, end], null = no match.
    /// ponytail: i{ over a multi-line block stays charwise (vim makes it linewise); quotes ignore backslash escapes; no counts.
    (int, int)? PairObject(int p, string key, bool around)
    {
        if (p >= _t.Length) return null;
        if (key is "\"" or "'" or "`") return QuoteObject(p, key[0], around);
        var (open, close) = key switch
        {
            "b" or "(" or ")" => ('(', ')'),
            "B" or "{" or "}" => ('{', '}'),
            "[" or "]" => ('[', ']'),
            "<" or ">" => ('<', '>'),
            _ => ('\0', '\0'),
        };
        if (open == '\0') return null;
        int s = -1, depth = 0;
        for (var i = p; i >= 0; i--)
        {
            var ch = _t[i];
            if (ch == close && i != p) depth++;
            else if (ch == open) { if (depth == 0) { s = i; break; } depth--; }
        }
        if (s < 0) return null;
        int e = -1;
        depth = 0;
        for (var j = s + 1; j < _t.Length; j++)
        {
            if (_t[j] == open) depth++;
            else if (_t[j] == close) { if (depth == 0) { e = j; break; } depth--; }
        }
        if (e < p) return null;
        if (around) return (s, e);
        int a = s + 1, b = e - 1;
        if (a <= b && _t[a] == '\n') a++;                                   // "{\n" : inner starts on the next line
        var ls = LineStart(e);
        if (ls > a && _t[ls..e].All(c => c is ' ' or '\t')) b = ls - 2;     // "\n}" : inner ends before the closing line
        return a <= b ? (a, b) : null;
    }

    static bool Ws(char c) => c is ' ' or '\t' or '\n' or '\r';

    bool BlankLine(int ls) => _t[ls..LineEnd(ls)].All(c => c is ' ' or '\t' or '\r');

    /// ip / ap as [start of first line, end of last line]: a run of blank or of non-blank lines; ap adds the blank run after
    /// (before, when the paragraph is last). ponytail: ap on a blank run takes the next paragraph, vim-style, but not counts.
    (int, int)? ParagraphObject(int p, bool around)
    {
        int Next(int ls) { var e = LineEnd(ls); return e < _t.Length ? e + 1 : -1; }
        int Prev(int ls) => ls > 0 ? LineStart(ls - 1) : -1;
        int Run(int ls, bool blank, Func<int, int> step)
        {
            while (step(ls) is var n && n >= 0 && BlankLine(n) == blank) ls = n;
            return ls;
        }
        var cur = LineStart(p);
        var isBlank = BlankLine(cur);
        int first = Run(cur, isBlank, Prev), last = Run(cur, isBlank, Next);
        if (around)
        {
            if (Next(last) is var nx && nx >= 0) last = Run(nx, BlankLine(nx), Next);
            else if (!isBlank && Prev(first) is var pv && pv >= 0) first = Run(pv, true, Prev);
        }
        return (first, LineEnd(last));
    }

    /// is / as: sentence ends at . ! ? (plus closing quotes/brackets) followed by whitespace, inside the paragraph.
    /// Whitespace between sentences counts as the next sentence's. ponytail: no abbreviations, no counts.
    (int, int)? SentenceObject(int p, bool around)
    {
        if (ParagraphObject(p, false) is not var (ps, pe0) || BlankLine(ps)) return null;
        var pe = pe0; // exclusive end
        var pos = ps;
        while (pos < pe && Ws(_t[pos])) pos++;
        while (pos < pe)
        {
            var end = pe - 1;
            for (var j = pos; j < pe; j++)
            {
                if (_t[j] is not ('.' or '!' or '?')) continue;
                var k = j + 1;
                while (k < pe && _t[k] is ')' or ']' or '"' or '\'') k++;
                if (k >= pe || Ws(_t[k])) { end = k - 1; break; }
                j = k - 1;
            }
            while (end > pos && Ws(_t[end])) end--;
            var next = end + 1;
            while (next < pe && Ws(_t[next])) next++;
            if (p < next || next >= pe)
            {
                if (!around) return (pos, end);
                if (next > end + 1) return (pos, next - 1); // trailing whitespace
                var s = pos;
                while (s > ps && Ws(_t[s - 1])) s--;        // none: leading instead
                return (s, end);
            }
            pos = next;
        }
        return null;
    }

    /// it / at: the innermost <tag>…</tag> around p. ponytail: regex scan, lenient closing, void elements skipped, no attributes with '>'.
    (int, int)? TagObject(int p, bool around)
    {
        var stack = new List<(string Name, int Start, int End)>();
        (int, int, int, int)? best = null;
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(_t, @"<(/?)([A-Za-z][\w:-]*)[^<>]*?(/?)>"))
        {
            var name = m.Groups[2].Value.ToLowerInvariant();
            if (m.Groups[3].Length > 0 || name is "br" or "hr" or "img" or "input" or "meta" or "link") continue;
            if (m.Groups[1].Length == 0) { stack.Add((name, m.Index, m.Index + m.Length)); continue; }
            var i = stack.FindLastIndex(t => t.Name == name);
            if (i < 0) continue;
            var open = stack[i];
            stack.RemoveRange(i, stack.Count - i);
            if (open.Start <= p && p < m.Index + m.Length && (best is not { } b || open.Start > b.Item1))
                best = (open.Start, open.End, m.Index, m.Index + m.Length);
        }
        if (best is not var (os, oe, cs, ce)) return null;
        if (around) return (os, ce - 1);
        return oe <= cs - 1 ? (oe, cs - 1) : null;
    }

    (int, int)? QuoteObject(int p, char q, bool around)
    {
        int ls = LineStart(p), le = LineEnd(p);
        var marks = new List<int>();
        for (var i = ls; i < le; i++) if (_t[i] == q) marks.Add(i);
        for (var k = 0; k + 1 < marks.Count; k += 2)
        {
            int s = marks[k], e = marks[k + 1];
            if (e < p) continue; // pair is behind the caret; vim then looks for the next pair ahead
            if (!around) return s + 1 <= e - 1 ? (s + 1, e - 1) : null;
            if (e + 1 < le && _t[e + 1] is ' ' or '\t') { while (e + 1 < le && _t[e + 1] is ' ' or '\t') e++; }
            else while (s > ls && _t[s - 1] is ' ' or '\t') s--;
            return (s, e);
        }
        return null;
    }

    int WordEnd(int p, bool big)
    {
        if (p >= _t.Length - 1) return Math.Max(0, _t.Length - 1);
        p++;
        while (p < _t.Length - 1 && Cls(p, big) == 0) p++;
        var cls = Cls(p, big);
        while (p < _t.Length - 1 && Cls(p + 1, big) == cls && cls != 0) p++;
        return p;
    }

    void Apply(Motion m)
    {
        if (m.Target < 0)
        {
            _op = null;
            return;
        }
        if (_op is { } op)
        {
            _op = null;
            Operate(op, buffer.Caret, m);
            return;
        }
        MoveTo(m.Target, m.Want);
        if (Mode != VimMode.Normal) ShowSelection();
    }

    // ---- operators

    void Operate(char op, int from, Motion m)
    {
        int s = Math.Min(from, m.Target), e = Math.Max(from, m.Target);
        if (m.Linewise)
        {
            OperateLines(op, from, LineStart(s), LineEnd(e));
            return;
        }
        if (m.Inclusive) e = Math.Min(e + 1, _t.Length);
        // Exclusive motion ending at the start of a later line stops at the end of the line before (dw on the last word).
        else if (e > s && e == LineStart(e) && LineStart(s) != e) e--;
        Register = (_t[s..e], false);
        ToClipboard();
        switch (op)
        {
            case 'y': MoveTo(s); break;
            case 'd':
                Edit(s, e - s, "");
                MoveTo(s);
                break;
            case 'c':
                buffer.BeginUndoGroup();
                Edit(s, e - s, "");
                StartInsert(s, groupOpen: true);
                break;
        }
    }

    /// ls..le: first line's start to last line's end (before its '\n').
    void OperateLines(char op, int from, int ls, int le)
    {
        Register = (_t[ls..le] + "\n", true);
        ToClipboard();
        switch (op)
        {
            case 'y':
                MoveTo(LineStart(from) == ls ? from : ls); // the caret ends on the first yanked line
                break;
            case 'd':
                if (le < _t.Length) Edit(ls, le + 1 - ls, "");
                else if (ls > 0) Edit(ls - 1, le - ls + 1, ""); // last line: take the '\n' before it
                else Edit(0, le, "");
                MoveTo(FirstNonBlank(Math.Min(ls, _t.Length)));
                break;
            case 'c':
                buffer.BeginUndoGroup();
                Edit(ls, le - ls, "");
                StartInsert(ls, groupOpen: true);
                break;
        }
    }

    void ToClipboard()
    {
        if (!_clip) return;
        _clip = false;
        ClipboardWrite?.Invoke(Register.Text);
    }

    void Put(bool after, (string, bool)? source = null)
    {
        var (text, linewise) = source ?? Register;
        if (text == "") return;
        var c = buffer.Caret;
        if (!linewise)
        {
            var at = after && c < LineEnd(c) ? c + 1 : c;
            Edit(at, 0, text);
            MoveTo(at + text.Length - 1);
            return;
        }
        if (!after)
        {
            Edit(LineStart(c), 0, text);
            MoveTo(FirstNonBlank(LineStart(c)));
            return;
        }
        var le = LineEnd(c);
        if (le < _t.Length) Edit(le + 1, 0, text);
        else Edit(le, 0, "\n" + text[..^1]); // after the last line: the register's trailing '\n' moves to the front
        MoveTo(FirstNonBlank(le + 1));
    }

    /// r{char}: replaces the char under the caret (no counts). Enter makes a line break; other chords cancel.
    // ponytail: with the Korean IME on, only Latin keys arrive here; Hangul replacement needs the host's text input.
    void ReplaceChar(string key)
    {
        var c = buffer.Caret;
        var ch = key switch { VimKey.Space => " ", VimKey.Enter => "\n", { Length: 1 } => key, _ => null };
        if (ch == null || LineEnd(c) <= c) return;
        Edit(c, 1, ch);
        MoveTo(ch == "\n" ? c + 1 : c);
    }

    void Join()
    {
        var c = buffer.Caret;
        var le = LineEnd(c);
        if (le >= _t.Length) return;
        var next = le + 1;
        while (next < _t.Length && _t[next] is ' ' or '\t') next++;
        var space = le > LineStart(c) && next < _t.Length && _t[next] != '\n' && _t[le - 1] is not (' ' or '\t');
        Edit(le, next - le, space ? " " : "");
        MoveTo(le);
    }

    void AfterUndo(int? at)
    {
        _t = buffer.Text;
        if (at is { } p) MoveTo(Math.Min(p, _t.Length));
    }

    // ---- visual

    void StartVisual(VimMode mode)
    {
        _anchor = buffer.Caret;
        SetVisual(mode);
    }

    void SetVisual(VimMode mode)
    {
        Mode = mode;
        ShowSelection();
    }

    void ShowSelection()
    {
        int a = _anchor, c = buffer.Caret, s = Math.Min(a, c), e = Math.Max(a, c);
        if (Mode == VimMode.VisualLine) buffer.Select(LineStart(s), Math.Min(LineEnd(e) + 1, _t.Length));
        else buffer.Select(s, Math.Min(e + 1, _t.Length));
    }

    void ExitVisual()
    {
        buffer.Select(0, 0);
        Mode = VimMode.Normal;
        MoveTo(buffer.Caret);
    }

    void VisualOperate(char op)
    {
        var linewise = Mode == VimMode.VisualLine;
        var (from, to) = (_anchor, buffer.Caret);
        ExitVisual();
        Operate(op, from, new Motion(to, Linewise: linewise, Inclusive: true));
    }

    // ---- hop

    bool PromptKey(string key)
    {
        switch (key)
        {
            case VimKey.Esc:
                Prompt = null;
                _op = null;
                break;
            case VimKey.Enter:
                var pattern = Prompt!;
                Prompt = null;
                if (pattern == "") _op = null;
                else StartHop(HopKind.Pattern, pattern);
                break;
            case VimKey.Backspace:
                if (Prompt!.Length > 0) Prompt = Prompt[..^1];
                break;
            case VimKey.Space: Prompt += " "; break;
            default:
                if (key.Length == 1) Prompt += key; // other chords (<C-x>) are ignored
                break;
        }
        return true;
    }

    void StartHop(HopKind kind, string pattern = "")
    {
        var c = buffer.Caret;
        var (vs, ve) = buffer.Visible;
        vs = Math.Max(0, vs);
        ve = Math.Min(ve, _t.Length);
        if (kind == HopKind.LineWords) (vs, ve) = (Math.Max(vs, LineStart(c)), Math.Min(ve, LineEnd(c)));
        var targets = new List<int>();
        switch (kind)
        {
            case HopKind.Words or HopKind.LineWords:
                for (var p = vs; p < ve; p++)
                    if (Cls(p, false) != 0 && (p == 0 || Cls(p - 1, false) != Cls(p, false))) targets.Add(p);
                break;
            case HopKind.Lines:
                for (var ls = LineStart(vs); ls <= ve; ls = LineEnd(ls) + 1)
                {
                    targets.Add(FirstNonBlank(ls));
                    if (LineEnd(ls) >= _t.Length) break;
                }
                break;
            case HopKind.Pattern:
                // ponytail: literal, case-sensitive (case_insensitive = false); vim regex if patterns need it.
                for (var p = _t.IndexOf(pattern, vs, StringComparison.Ordinal); p >= 0 && p < ve; p = _t.IndexOf(pattern, p + 1, StringComparison.Ordinal))
                    targets.Add(p);
                break;
        }
        targets.Remove(c);
        if (IsHidden is { } hidden) targets.RemoveAll(p => hidden(p)); // e.g. a concealed link URL: no label there
        if (targets.Count <= 1)
        {
            if (targets.Count == 1) Apply(new Motion(targets[0]));
            else _op = null;
            return;
        }
        // Like hop.nvim: the closest targets get the shortest labels.
        var line = LineOf(c);
        var column = c - LineStart(c);
        targets = targets.OrderBy(p => Math.Abs(LineOf(p) - line)).ThenBy(p => Math.Abs(p - LineStart(p) - column)).ToList();
        var labels = HopLabels(targets.Count);
        _hop = targets.Select((p, i) => (labels[i], p)).ToList();
        HopTyped = "";
    }

    // ponytail: counts line breaks per call, O(text) per target; fine for a screenful, cache line starts for big files.
    int LineOf(int p) => _t.AsSpan(0, Math.Min(p, _t.Length)).Count('\n');

    bool HopKey(string key)
    {
        if (key.Length == 1 && char.IsAsciiLetterLower(key[0]))
        {
            HopTyped += key;
            var hit = _hop!.FindIndex(h => h.Label == HopTyped);
            if (hit >= 0)
            {
                var target = _hop[hit].Offset;
                EndHop();
                Apply(new Motion(target));
                return true;
            }
            if (_hop.Any(h => h.Label.StartsWith(HopTyped, StringComparison.Ordinal))) return true;
        }
        // Esc, a key matching no label, or anything else cancels the hop and a pending operator.
        EndHop();
        _op = null;
        return true;
    }

    void EndHop()
    {
        _hop = null;
        HopTyped = "";
    }

    /// n prefix-free labels, shortest first: the first keys stay single-key labels and the last ones become prefixes
    /// of longer labels, using as few prefixes as fit n (the hop.nvim / easymotion idea).
    public static List<string> HopLabels(int n)
    {
        var k = HopKeys.Length;
        if (n <= k) return HopKeys[..n].Select(ch => ch.ToString()).ToList();
        for (var prefixes = 1; ; prefixes++)
        {
            var singles = k - prefixes;
            var rest = n - singles;
            if (rest > prefixes * k && prefixes < k) continue;
            var res = HopKeys[..singles].Select(ch => ch.ToString()).ToList();
            for (var i = 0; i < prefixes; i++)
            {
                var count = rest / prefixes + (i < rest % prefixes ? 1 : 0);
                if (count > 0) res.AddRange(HopLabels(count).Select(s => HopKeys[singles + i] + s));
            }
            return res.OrderBy(l => l.Length).ToList(); // stable; matters only when every key is a prefix
        }
    }

    // ---- helpers

    void StartInsert(int at, bool groupOpen = false)
    {
        if (!groupOpen) buffer.BeginUndoGroup();
        ClearPending();
        Mode = VimMode.Insert;
        buffer.Caret = at;
    }

    void ClearPending()
    {
        _op = null;
        _g = false;
        _z = false;
        _replace = false;
        _quote = false;
        _clip = false;
        _find = null;
        _obj = null;
        _leader = null;
    }

    void Edit(int offset, int length, string text)
    {
        buffer.Replace(offset, length, text);
        _t = buffer.Text;
    }

    /// Moves the caret; outside insert mode it never sits on a line's '\n' (except on an empty line).
    void MoveTo(int p, int? want = null)
    {
        p = Math.Clamp(p, 0, _t.Length);
        var le = LineEnd(p);
        if (Mode != VimMode.Insert && le > LineStart(p)) p = Math.Min(p, le - 1);
        buffer.Caret = p;
        _want = want;
    }

    int LineStart(int p) => p <= 0 ? 0 : _t.LastIndexOf('\n', Math.Min(p, _t.Length) - 1) + 1;

    int LineEnd(int p)
    {
        var i = p >= _t.Length ? -1 : _t.IndexOf('\n', p);
        return i < 0 ? _t.Length : i;
    }

    int FirstNonBlank(int p)
    {
        var i = LineStart(p);
        while (i < _t.Length && _t[i] is ' ' or '\t') i++;
        return i;
    }
}
