using System.Text.Json;
using EditorCore;

namespace EditorDesktop;

/// An open file remembered in a session.
public sealed record SessionBuffer(string Path, int Caret);

/// Working directory, open files in order, the one shown, and optional Agent Chat threads (editor/docs/sessions.md, chat.md).
public sealed record Session(
    string? WorkingDirectory,
    List<SessionBuffer> Buffers,
    string? Current,
    List<ChatThread>? Chats = null,
    string? CurrentChatId = null);

/// One JSON file per session: ApplicationData/editor/sessions/<name>.json. "last" is written automatically.
static class Sessions
{
    public const string Last = "last";
    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "editor", "sessions");

    static string FileOf(string name) => Path.Combine(Dir, name + ".json");

    /// Newest first.
    public static List<(string Name, DateTime Modified)> List()
    {
        if (!Directory.Exists(Dir)) return [];
        return new DirectoryInfo(Dir).EnumerateFiles("*.json")
            .Select(f => (Path.GetFileNameWithoutExtension(f.Name), f.LastWriteTime))
            .OrderByDescending(x => x.LastWriteTime).ToList();
    }

    /// null when missing or unreadable.
    public static Session? Read(string name)
    {
        try { return JsonSerializer.Deserialize<Session>(File.ReadAllText(FileOf(name))); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    /// Temp file + move, like EditorBuffer.Save, so a crash never leaves half a session.
    public static void Write(string name, Session session)
    {
        Directory.CreateDirectory(Dir);
        var path = FileOf(name);
        var temp = path + ".saving~";
        File.WriteAllText(temp, JsonSerializer.Serialize(session, Settings.Options));
        File.Move(temp, path, overwrite: true);
    }

    public static void Delete(string name) => File.Delete(FileOf(name));
}
