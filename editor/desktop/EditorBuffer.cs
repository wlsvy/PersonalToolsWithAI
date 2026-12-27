using System.Text;
using System.Text.Json;
using AvaloniaEdit.Document;

namespace EditorDesktop;

/// An open file (or unnamed text): its own document, undo history and caret. Line breaks are "\n" in the document;
/// the file's own line break and UTF-8 BOM are restored on save.
sealed class EditorBuffer
{
    static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];
    // Throws on invalid bytes: a non-UTF-8 file (e.g. CP949) must not open, or saving would corrupt it.
    static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public int Id { get; }
    public string? Path { get; private set; }
    public TextDocument Document { get; }
    public int Caret { get; set; }
    string _newLine = Environment.NewLine;
    bool _bom;

    EditorBuffer(int id, string? path, string text)
    {
        Id = id;
        Path = path;
        Document = new TextDocument(text);
    }

    /// The always-open notepad: never saved, never "modified" (so no save prompts), kept only in memory.
    public bool IsScratch { get; private init; }
    public bool IsModified => !IsScratch && !Document.UndoStack.IsOriginalFile;
    public string Name => IsScratch ? "[Scratch]" : Path == null ? EditorCore.BufferTree.NoName : System.IO.Path.GetFileName(Path);

    public static EditorBuffer Empty(int id) => new(id, null, "");
    public static EditorBuffer Scratch(int id) => new(id, null, "") { IsScratch = true };

    public static EditorBuffer Load(int id, string path)
    {
        var bytes = File.ReadAllBytes(path);
        var bom = bytes.AsSpan().StartsWith(Bom);
        var text = StrictUtf8.GetString(bom ? bytes[3..] : bytes); // DecoderFallbackException for non-UTF-8
        var newLine = text.Contains("\r\n") ? "\r\n" : text.Contains('\n') ? "\n" : Environment.NewLine;
        return new EditorBuffer(id, path, text.Replace("\r\n", "\n")) { _newLine = newLine, _bom = bom };
    }

    /// :e! — rereads the file, dropping unsaved changes and undo history. Throws like Load (the buffer is untouched then).
    public void Reload()
    {
        var fresh = Load(Id, Path ?? throw new InvalidOperationException("no path"));
        _newLine = fresh._newLine;
        _bom = fresh._bom;
        Document.Text = fresh.Document.Text;
        Document.UndoStack.ClearAll();
        Document.UndoStack.MarkAsOriginalFile();
        Caret = Math.Min(Caret, Document.TextLength);
    }

    /// Writes to a temp file next to the target, then swaps it in, so a failed write never leaves a half-written file.
    public void Save(string? path = null)
    {
        path ??= Path ?? throw new InvalidOperationException("no path");
        var text = Document.Text;
        if (_newLine != "\n") text = text.Replace("\n", _newLine);
        var bytes = Encoding.UTF8.GetBytes(text);
        if (_bom) bytes = [.. Bom, .. bytes];
        var temp = path + ".saving~";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
        Path = path;
        Document.UndoStack.MarkAsOriginalFile();
    }
}

/// Settings kept between runs: ApplicationData/editor/settings.json (%APPDATA% on Windows, ~/Library/Application Support on macOS).
sealed class Settings
{
    static readonly string File = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "editor", "settings.json");
    // Indented, Korean unescaped: the weather places are meant to be edited by hand.
    public static readonly JsonSerializerOptions Options =new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string? WorkingDirectory { get; set; }
    /// Pane widths in pixels as the splitters left them; null = default.
    public double? SidebarWidth { get; set; }
    public double? LogWidth { get; set; }
    /// What the right pane shows: "images" (default), "toc", "log" or "none". LogWidth is that pane's width.
    public string? RightPanel { get; set; }
    /// Separate Agent Chat pane on the far right (E36), chosen local CLI agent ("claude" or "antigravity"), and per-agent model/effort.
    public bool? ChatVisible { get; set; }
    public double? ChatWidth { get; set; }
    public string? Agent { get; set; }
    public string? ClaudeModel { get; set; }
    public string? ClaudeEffort { get; set; }
    public string? AgyModel { get; set; }
    public string? AgyEffort { get; set; }

    public (string? Model, string? Effort) GetModelPrefs(string? agentId) =>
        EditorCore.ChatAgentCatalog.NormalizeAgent(agentId) == EditorCore.ChatAgentCatalog.Antigravity
            ? (AgyModel, AgyEffort)
            : (ClaudeModel, ClaudeEffort);

    public void SetModelPrefs(string? agentId, string? model, string? effort)
    {
        if (EditorCore.ChatAgentCatalog.NormalizeAgent(agentId) == EditorCore.ChatAgentCatalog.Antigravity)
            (AgyModel, AgyEffort) = (model, effort);
        else
            (ClaudeModel, ClaudeEffort) = (model, effort);
    }
    /// Buffer tab folded to its icon rail (Space e).
    public bool? SidebarFolded { get; set; }
    public bool? LineNumbers { get; set; }
    public bool? StickyScroll { get; set; }
    /// Typography (ProbeWindow.Typography.cs); null = default. LineHeight is a multiple of the font's line height.
    public string? EditorFont { get; set; }
    public double? EditorFontSize { get; set; }
    public double? EditorLineHeight { get; set; }
    /// Left and right padding of the edit panel in pixels.
    public double? EditorMargin { get; set; }
    /// Font weight ("Normal" / "Medium" / "Bold") and italic of the edit panel and the system panels; null = default.
    public string? EditorWeight { get; set; }
    public bool? EditorItalic { get; set; }
    public string? UiWeight { get; set; }
    public bool? UiItalic { get; set; }
    public string? UiFont { get; set; }
    public double? UiLetterSpacing { get; set; }
    /// Keystroke-reactive ambient bottom-edge glow settings (E38, TypingGlowOverlay.cs); null = default.
    public TypingGlowConfig? TypingGlow { get; set; }
    /// Weather places for the backdrop and title-bar badge; the first is the main one. Missing → defaults (written back on the next save).
    public List<WeatherPlace>? WeatherPlaces { get; set; }

    public static Settings Load()
    {
        Settings s;
        try { s = JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(File)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { s = new(); }
        s.WeatherPlaces ??= [.. WeatherService.DefaultPlaces];
        return s;
    }

    public void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this, Options));
    }
}
