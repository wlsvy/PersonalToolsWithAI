using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using EditorCore;

namespace EditorDesktop;

/// A row of the vertical buffer tab (view of EditorCore.BufferRow).
public sealed record SidebarRow(string Prefix, string Label, Geometry Icon, IBrush IconBrush, FontWeight Weight, string Number, string Modified, int? BufferId, string Chevron = "", string? FoldKey = null)
{
    public bool IsFolder => FoldKey != null;
}

/// Working directory, buffers (open / new / save / close / delete / switch) and the vertical buffer tab.
public partial class ProbeWindow
{
    // Material Design icons (Apache 2.0).
    static readonly Geometry FolderIcon = Geometry.Parse("M19,20H4C2.89,20 2,19.1 2,18V6C2,4.89 2.89,4 4,4H10L12,6H19A2,2 0 0,1 21,8H21L4,8V18L6.14,10H23.21L20.93,18.5C20.7,19.37 19.92,20 19,20Z");
    static readonly Geometry MarkdownIcon = Geometry.Parse("M20.56 18H3.44C2.65 18 2 17.37 2 16.59V7.41C2 6.63 2.65 6 3.44 6H20.56C21.35 6 22 6.63 22 7.41V16.59C22 17.37 21.35 18 20.56 18M6.81 15.19V11.53L8.73 13.88L10.65 11.53V15.19H12.58V8.81H10.65L8.73 11.16L6.81 8.81H4.89V15.19H6.81M19.69 12H17.77V8.81H15.85V12H13.92L16.81 15.28L19.69 12Z");
    static readonly Geometry CodeIcon = Geometry.Parse("M14.6,16.6L19.2,12L14.6,7.4L16,6L22,12L16,18L14.6,16.6M9.4,16.6L4.8,12L9.4,7.4L8,6L2,12L8,18L9.4,16.6Z");
    static readonly Geometry FileIcon = Geometry.Parse("M13,9H18.5L13,3.5V9M6,2H14L20,8V20A2,2 0 0,1 18,22H6C4.89,22 4,21.1 4,20V4C4,2.89 4.89,2 6,2M15,18V16H6V18H15M18,14V12H6V14H18Z");
    // Sidebar icons are one ink color: near-black on the light theme, light gray on the dark one (RefreshBuffers runs on theme change).
    static readonly IBrush InkLight = new SolidColorBrush(Color.Parse("#2B2F36"));
    static readonly IBrush InkDark = new SolidColorBrush(Color.Parse("#D4D8DF"));
    IBrush Ink => ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? InkDark : InkLight;
    static readonly string[] CodeExtensions = [".cs", ".axaml", ".xaml", ".csproj", ".json", ".js", ".ts", ".lua", ".py", ".go", ".sh", ".ps1", ".html", ".css", ".xml", ".yml", ".yaml", ".toml", ".sql"];

    readonly Settings _settings = Settings.Load();
    readonly List<EditorBuffer> _buffers = [];
    EditorBuffer _current = null!;
    EditorBuffer _scratch = null!; // the always-open notepad; survives session loads, never closes, never saved
    int _nextBufferId = 1;
    string _cwd = "";
    bool _syncingSidebar;
    DispatcherTimer? _toastTimer;

    // ponytail: fold state lives only for this run, keyed by the folder's path under the working directory.
    readonly HashSet<string> _foldedDirs = [];

    /// Drops the rows under folded folders.
    IEnumerable<BufferRow> FoldedView(IEnumerable<BufferRow> rows)
    {
        var hideBelow = int.MaxValue; // depth of the folded folder we are inside
        foreach (var r in rows)
        {
            if (r.Depth > hideBelow) continue;
            hideBelow = int.MaxValue;
            yield return r;
            if (r.IsDirectory && _foldedDirs.Contains(r.Key)) hideBelow = r.Depth;
        }
    }

    void InitBuffers()
    {
        _cwd = _settings.WorkingDirectory is { } d && Directory.Exists(d) ? d : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var list in new[] { BufferList, BufferRail })
            list.Tapped += (_, _) =>
            {
                if (!_syncingSidebar && list.SelectedItem is SidebarRow { FoldKey: { } key })
                {
                    if (!_foldedDirs.Remove(key)) _foldedDirs.Add(key);
                    RefreshBuffers();
                }
                else if (!_syncingSidebar && list.SelectedItem is SidebarRow { BufferId: { } id }) SwitchTo(_buffers.First(b => b.Id == id));
                Editor.TextArea.Focus();
            };
        _scratch = NewBuffer(EditorBuffer.Scratch);
        LoadSession(Sessions.Read(Sessions.Last) ?? new Session(null, [], null));
    }

    EditorBuffer NewBuffer(Func<int, EditorBuffer> create)
    {
        var buffer = create(_nextBufferId);
        _nextBufferId++;
        buffer.Document.Changed += (_, e) => Add($"DocChange -{e.RemovalLength} +\"{Show(e.InsertedText.Text)}\"");
        buffer.Document.UndoStack.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(buffer.Document.UndoStack.IsOriginalFile)) RefreshBuffers();
        };
        _buffers.Add(buffer);
        return buffer;
    }

    /// Makes buffer the one in the editor. Leaves insert/visual/pending state first so the old document's
    /// undo group closes and no half-typed command carries over.
    void ShowBuffer(EditorBuffer buffer)
    {
        if (_current != null)
        {
            LeaveInsert(commitPreedit: true);
            _current.Caret = Editor.CaretOffset;
        }
        _current = buffer;
        Editor.Document = buffer.Document;
        Editor.CaretOffset = Math.Min(buffer.Caret, buffer.Document.TextLength);
        Editor.TextArea.Caret.BringCaretToView();
        RefreshBuffers();
        SaveSession();
    }

    void SwitchTo(EditorBuffer buffer)
    {
        if (buffer != _current) ShowBuffer(buffer);
    }

    void CycleBuffer(int step)
    {
        var i = _buffers.IndexOf(_current);
        SwitchTo(_buffers[(i + step + _buffers.Count) % _buffers.Count]);
    }

    /// Redraws the vertical tab, window title and status line.
    void RefreshBuffers()
    {
        var rows = FoldedView(BufferTree.Build(_cwd, _buffers.Where(b => !b.IsScratch).Select(b => (b.Id, b.Path)))).Select(r =>
        {
            var buffer = r.BufferId is { } id ? _buffers.First(b => b.Id == id) : null;
            var (icon, brush) = r.IsDirectory ? (FolderIcon, Ink) : IconFor(r.Label);
            return new SidebarRow(r.Prefix, r.Label, icon, brush, buffer == _current ? FontWeight.Bold : FontWeight.Medium,
                buffer != null ? $"#{buffer.Id}" : "", buffer?.IsModified == true ? "●" : "", r.BufferId,
                r.IsDirectory ? (_foldedDirs.Contains(r.Key) ? "▸" : "▾") : "", r.IsDirectory ? r.Key : null);
        }).ToList();
        // The notepad always heads the tree, outside the folder layout.
        rows.Insert(0, new SidebarRow("", _scratch.Name, FileIcon, Ink, _scratch == _current ? FontWeight.Bold : FontWeight.Medium, $"#{_scratch.Id}", "", _scratch.Id));
        // Folded rail: buffers only, in open order (the tree's folders don't fit in 44px).
        var rail = _buffers.Select(b =>
        {
            var (icon, brush) = IconFor(b.Name);
            return new SidebarRow("", b.Path is { } p ? Relative(p) : b.Name, icon, brush, FontWeight.Medium, $"#{b.Id}", b.IsModified ? "●" : "", b.Id);
        }).ToList();
        _syncingSidebar = true;
        BufferList.ItemsSource = rows;
        BufferList.SelectedItem = rows.FirstOrDefault(r => r.BufferId == _current.Id);
        BufferRail.ItemsSource = rail;
        BufferRail.SelectedItem = rail.FirstOrDefault(r => r.BufferId == _current.Id);
        _syncingSidebar = false;
        Title = TitleText.Text = $"{_current.Name}{(_current.IsModified ? " ●" : "")} — editor";
        RefreshFrameTitles();
        UpdateStatus();
    }

    (Geometry, IBrush) IconFor(string name)
    {
        var ext = Path.GetExtension(name).ToLowerInvariant();
        return ext == ".md" ? (MarkdownIcon, Ink) : CodeExtensions.Contains(ext) ? (CodeIcon, Ink) : (FileIcon, Ink);
    }

    string Relative(string path)
    {
        var rel = Path.GetRelativePath(_cwd, path);
        return rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel) ? path : rel;
    }

    // ---- commands

    async void SetWorkingDirectory()
    {
        var start = await StorageProvider.TryGetFolderFromPathAsync(_cwd);
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "작업 디렉터리", SuggestedStartLocation = start });
        if (picked is [var folder, ..] && folder.TryGetLocalPath() is { } path)
        {
            _cwd = path;
            _settings.WorkingDirectory = path;
            TrySave(_settings.Save, "설정 저장");
            RefreshBuffers();
            SaveSession();
            Toast($"작업 디렉터리: {path}");
        }
        Editor.TextArea.Focus();
    }

    async void OpenFiles()
    {
        var start = await StorageProvider.TryGetFolderFromPathAsync(_cwd);
        var picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "파일 열기", AllowMultiple = true, SuggestedStartLocation = start });
        foreach (var file in picked)
            if (file.TryGetLocalPath() is { } path) OpenPath(path);
        Editor.TextArea.Focus();
    }

    void OpenPath(string path)
    {
        path = Path.GetFullPath(path);
        if (_buffers.FirstOrDefault(b => b.Path != null && string.Equals(b.Path, path, PathComparison)) is { } open)
        {
            SwitchTo(open);
            return;
        }
        try
        {
            var buffer = NewBuffer(id => EditorBuffer.Load(id, path));
            // An untouched empty [No Name] buffer is replaced, like vim does on :e.
            if (_current is { Path: null, IsModified: false, IsScratch: false } blank && blank.Document.TextLength == 0) _buffers.Remove(blank);
            ShowBuffer(buffer);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
        {
            Toast(e is System.Text.DecoderFallbackException ? $"UTF-8 파일이 아니라서 열지 않았어요: {path}" : $"열 수 없어요: {e.Message}", error: true);
        }
    }

    static StringComparison PathComparison => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// :e! — the file on disk replaces the buffer; unsaved changes are asked about first.
    void ReloadCurrent()
    {
        var buffer = _current;
        if (buffer.Path == null) { Toast("파일 이름이 없는 버퍼는 새로고침할 수 없어요", error: true); return; }
        void Run()
        {
            try
            {
                buffer.Reload();
                if (buffer == _current) Editor.CaretOffset = buffer.Caret;
                RefreshBuffers();
                Toast("새로고침했어요");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.DecoderFallbackException)
            {
                Toast($"새로고침하지 못했어요: {e.Message}", error: true);
            }
            Editor.TextArea.Focus();
        }
        if (!buffer.IsModified) Run();
        else ShowChoices("저장하지 않은 변경을 버리고 다시 읽을까요?", [new(() => "취소", () => Editor.TextArea.Focus()), new(() => "버리고 새로고침", Run)]);
    }

    void NewFile() => ShowInput("새 파일 (작업 디렉터리 기준 경로)", "", name =>
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        var path = Path.GetFullPath(Path.Combine(_cwd, name.Trim()));
        if (File.Exists(path))
        {
            Toast("이미 있는 파일이라 열었어요");
            OpenPath(path);
            return;
        }
        if (TrySave(() =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "");
            }, "파일 만들기"))
            OpenPath(path);
    });

    void SaveCurrent(Action? then = null)
    {
        if (_vim.Mode == VimMode.Insert) _ime.CommitPreedit();
        var buffer = _current;
        if (buffer.IsScratch)
        {
            Toast("임시 버퍼는 파일로 저장되지 않아요");
            return;
        }
        if (buffer.Path == null)
        {
            ShowInput("저장할 파일 이름 (작업 디렉터리 기준 경로)", "", name =>
            {
                if (string.IsNullOrWhiteSpace(name)) return;
                var path = Path.GetFullPath(Path.Combine(_cwd, name.Trim()));
                if (File.Exists(path))
                {
                    Toast("이미 있는 파일이에요. 다른 이름을 써 주세요", error: true);
                    return;
                }
                if (TrySave(() =>
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        buffer.Save(path);
                    }, "저장"))
                {
                    RefreshBuffers();
                    SaveSession(); // a [No Name] just got a path
                    Toast($"저장했어요: {Relative(path)}");
                    then?.Invoke();
                }
            });
            return;
        }
        if (!TrySave(() => buffer.Save(), "저장")) return;
        Toast($"저장했어요: {Relative(buffer.Path)}");
        then?.Invoke();
    }

    void CloseCurrent()
    {
        var buffer = _current;
        if (buffer.IsScratch)
        {
            Toast("임시 버퍼는 닫을 수 없어요");
            return;
        }
        if (!buffer.IsModified)
        {
            Remove(buffer);
            return;
        }
        ShowChoices($"{buffer.Name}에 저장하지 않은 내용이 있어요.",
        [
            new(() => "저장하고 닫기", () => SaveCurrent(() => Remove(buffer))),
            new(() => "저장하지 않고 닫기", () => Remove(buffer)),
            new(() => "취소", () => { }),
        ]);
    }

    void DeleteCurrentFile()
    {
        var buffer = _current;
        if (buffer.Path is not { } path)
        {
            Toast("파일과 연결되지 않은 버퍼예요", error: true);
            return;
        }
        ShowChoices($"{Relative(path)} 파일을 지울까요? 휴지통으로 가지 않고 바로 지워져요.",
        [
            new(() => "취소", () => { }),
            new(() => "지우기", () =>
            {
                if (!TrySave(() => File.Delete(path), "파일 지우기")) return;
                Remove(buffer);
                Toast($"지웠어요: {Relative(path)}");
            }),
        ]);
    }

    /// Drops a buffer; the editor never shows nothing, so closing the last one opens an empty [No Name].
    void Remove(EditorBuffer buffer)
    {
        var i = _buffers.IndexOf(buffer);
        _buffers.Remove(buffer);
        if (buffer != _current)
        {
            RefreshBuffers();
            SaveSession();
            return;
        }
        _current = null!; // the closed buffer's caret / undo group need not be kept
        LeaveInsert(commitPreedit: false);
        ShowBuffer(_buffers.Count > 0 ? _buffers[Math.Min(i, _buffers.Count - 1)] : NewBuffer(EditorBuffer.Empty));
    }

    bool TrySave(Action act, string what)
    {
        try
        {
            act();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Toast($"{what} 실패: {e.Message}", error: true);
            return false;
        }
    }

    // ---- toast (rss/desk: messages bottom-right for a moment, errors red and longer)

    void Toast(string message, bool error = false)
    {
        ToastText.Text = message;
        ToastBox.Background = this.TryFindResource(error ? "ToastErrorBg" : "ToastBg", ActualThemeVariant, out var bg) && bg is IBrush brush ? brush : Brushes.DimGray;
        ToastBox.IsVisible = true;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer(TimeSpan.FromSeconds(error ? 6 : 2.5), DispatcherPriority.Normal, (_, _) =>
        {
            ToastBox.IsVisible = false;
            _toastTimer?.Stop();
        });
        _toastTimer.Start();
        Add($"── toast{(error ? " (error)" : "")}: {message}");
    }

}
