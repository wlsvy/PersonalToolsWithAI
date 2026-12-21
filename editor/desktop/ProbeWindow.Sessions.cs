using EditorCore;

namespace EditorDesktop;

/// resession-style sessions (TIL/neovimConfig/lua/plugins/resession.lua): Space ss save, Space sl load, Space sd delete.
/// "last" is rewritten on every buffer change and at exit, and opened on start (editor/docs/sessions.md).
public partial class ProbeWindow
{
    string? _sessionName; // loaded or saved by name; prefills Space ss. Start-up "last" leaves it null.

    Session CaptureSession() => new(_cwd,
        _buffers.Where(b => b.Path != null).Select(b => new SessionBuffer(b.Path!, b == _current ? Editor.CaretOffset : b.Caret)).ToList(),
        _current?.Path,
        CaptureChats(),
        _activeChat.Id);

    /// Auto-save of "last"; failures only go to the log (the session is a convenience).
    void SaveSession()
    {
        try { Sessions.Write(Sessions.Last, CaptureSession()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Add($"── session save failed: {e.Message}"); }
    }

    /// Replaces every open buffer with the session's. Missing or non-UTF-8 files are skipped with a toast;
    /// a working directory that no longer exists is left as it is.
    void LoadSession(Session session)
    {
        if (_current != null) _vim.Handle(VimKey.Esc);
        _buffers.RemoveAll(b => b != _scratch); // the notepad keeps its text across loads
        _current = null!;
        if (session.WorkingDirectory is { } dir && Directory.Exists(dir) && dir != _cwd)
        {
            _cwd = dir;
            _settings.WorkingDirectory = dir;
            TrySave(_settings.Save, "설정 저장");
        }
        EditorBuffer? current = null;
        var skipped = 0;
        foreach (var entry in session.Buffers)
        {
            try
            {
                var buffer = NewBuffer(id => EditorBuffer.Load(id, entry.Path));
                buffer.Caret = entry.Caret; // ShowBuffer clamps it if the file got shorter
                if (string.Equals(entry.Path, session.Current, PathComparison)) current = buffer;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
            {
                skipped++;
                Add($"── session skipped {entry.Path}: {e.Message}");
            }
        }
        ShowBuffer(current ?? _buffers.Find(b => b != _scratch) ?? _scratch);
        RestoreChats(session.Chats, session.CurrentChatId);
        if (skipped > 0) Toast($"세션의 파일 {skipped}개를 열지 못했어요 (지워졌거나 UTF-8이 아니에요)", error: true);
    }

    void SaveNamedSession() => ShowInput("세션 저장 (이름)", _sessionName ?? "", input =>
    {
        var name = input.Trim();
        if (!SessionName.IsValid(name))
        {
            Toast($"세션 이름으로 쓸 수 없어요: \"{input}\" (/ \\ : * ? \" < > | 와 빈 이름은 안 돼요)", error: true);
            return;
        }
        if (!TrySave(() => Sessions.Write(name, CaptureSession()), "세션 저장")) return;
        _sessionName = name;
        Toast($"세션 저장: {name}");
    });

    /// Session list for Space sl / Space sd, newest first, with when it was saved and how many files it holds.
    void PickSession(string title, Action<string> pick)
    {
        var sessions = Sessions.List();
        if (sessions.Count == 0)
        {
            Toast("저장된 세션이 없어요");
            return;
        }
        ShowList(title, sessions.Select(s => new PaletteCommand(() => s.Name, () => pick(s.Name),
            $"{s.Modified:yyyy-MM-dd HH:mm} · 파일 {Sessions.Read(s.Name)?.Buffers.Count ?? 0}개")).ToList());
    }

    void LoadSessionCommand() => PickSession("세션 불러오기", name =>
    {
        if (Sessions.Read(name) is not { } session)
        {
            Toast($"세션을 읽지 못했어요: {name}", error: true);
            return;
        }
        void Load()
        {
            LoadSession(session);
            _sessionName = name;
            HideDashboard(); // loading means "go work"
            Toast($"세션 불러옴: {name}");
        }
        var unsaved = _buffers.Where(b => b.IsModified).ToList();
        if (unsaved.Count == 0)
        {
            Load();
            return;
        }
        ShowChoices($"저장하지 않은 버퍼가 {unsaved.Count}개 있어요: {string.Join(", ", unsaved.Select(b => b.Name))}",
        [
            new(() => "취소", () => { }),
            new(() => "모두 저장하고 불러오기", () =>
            {
                if (SaveAll(unsaved)) Load();
            }),
            new(() => "저장하지 않고 불러오기", Load),
        ]);
    });

    void DeleteSessionCommand() => PickSession("세션 지우기", name => ShowChoices($"세션 {name}을 지울까요?",
    [
        new(() => "취소", () => { }),
        new(() => "지우기", () =>
        {
            if (!TrySave(() => Sessions.Delete(name), "세션 지우기")) return;
            if (string.Equals(name, _sessionName, PathComparison)) _sessionName = null;
            Toast($"세션 지움: {name}");
        }),
    ]));
}
