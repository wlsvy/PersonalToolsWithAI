namespace EditorCore;

/// One line of the buffer list: tree guide prefix ("│ ├ └"), label, and the buffer it opens (null for folders).
/// Depth: 0 at the top; Key identifies a folder row (for folding) and is "" for files.
public sealed record BufferRow(string Prefix, string Label, bool IsDirectory, int? BufferId, int Depth = 0, string Key = "");

/// Lays open buffers out as a folder tree under a root directory, like neo-tree's buffers view:
/// folders first, then files (ordinal order); a folder whose only child is one folder shares its row ("rss\desktop").
/// Buffers outside the root sit under a folder row with their full directory; unnamed buffers are "[No Name]" files at the top.
public static class BufferTree
{
    sealed class Node
    {
        public readonly SortedDictionary<string, Node> Dirs = new(StringComparer.Ordinal);
        public readonly List<(string Name, int Id)> Files = [];
    }

    public const string NoName = "[No Name]";

    public static List<BufferRow> Build(string root, IEnumerable<(int Id, string? Path)> buffers)
    {
        var top = new Node();
        foreach (var (id, path) in buffers)
        {
            if (path == null)
            {
                top.Files.Add((NoName, id));
                continue;
            }
            var rel = Path.GetRelativePath(root, path);
            var outside = Path.IsPathRooted(rel) || rel == ".." || rel.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || rel.StartsWith("../", StringComparison.Ordinal);
            string[] dirs = outside
                ? [Path.GetDirectoryName(path) ?? path]
                : rel.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)[..^1];
            var node = top;
            foreach (var dir in dirs)
            {
                if (!node.Dirs.TryGetValue(dir, out var child)) node.Dirs[dir] = child = new Node();
                node = child;
            }
            node.Files.Add((Path.GetFileName(path), id));
        }
        var rows = new List<BufferRow>();
        Emit(top, "", isTop: true, rows, 0, "");
        return rows;
    }

    static void Emit(Node node, string indent, bool isTop, List<BufferRow> rows, int depth, string key)
    {
        var files = node.Files.OrderBy(f => f.Name, StringComparer.Ordinal).ThenBy(f => f.Id).ToList();
        var count = node.Dirs.Count + files.Count;
        var i = 0;
        foreach (var (name, child) in node.Dirs)
        {
            var last = ++i == count;
            var (label, inner) = (name, child);
            while (inner.Files.Count == 0 && inner.Dirs.Count == 1)
            {
                var (nextName, next) = inner.Dirs.First();
                (label, inner) = (label + Path.DirectorySeparatorChar + nextName, next);
            }
            var dirKey = key + "/" + label;
            rows.Add(new BufferRow(Guide(indent, last, isTop), label, true, null, depth, dirKey));
            Emit(inner, isTop ? "" : indent + (last ? "  " : "│ "), isTop: false, rows, depth + 1, dirKey);
        }
        foreach (var (name, id) in files)
            rows.Add(new BufferRow(Guide(indent, ++i == count, isTop), name, false, id, depth));
    }

    static string Guide(string indent, bool last, bool isTop) => isTop ? "" : indent + (last ? "└ " : "├ ");
}
