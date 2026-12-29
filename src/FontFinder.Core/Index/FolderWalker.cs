namespace FontFinder.Core.Index;

public sealed record FoundFile(string Path, long Size, long Stamp);

public sealed class WalkResult
{
    public Dictionary<string, FoundFile> Fonts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Archives { get; } = [];
    public List<string> Unsupported { get; } = [];
    public List<string> OnlineOnly { get; } = [];
    public List<string> Unreadable { get; } = [];
    /// <summary>Sources that could not be reached at all, such as an unplugged drive.</summary>
    public List<string> Offline { get; } = [];
}

/// <summary>Finds font files without following links, opening archives or downloading cloud placeholders.</summary>
public static class FolderWalker
{
    private static readonly HashSet<string> FontTypes = new(StringComparer.OrdinalIgnoreCase) { ".ttf", ".otf", ".ttc", ".otc" };
    private static readonly HashSet<string> OldTypes = new(StringComparer.OrdinalIgnoreCase) { ".pfb", ".pfm", ".afm", ".fon", ".fnt", ".dfont", ".woff", ".woff2", ".eot", ".suit" };
    private static readonly HashSet<string> ArchiveTypes = new(StringComparer.OrdinalIgnoreCase) { ".zip", ".rar", ".7z" };
    private const FileAttributes Placeholder = FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000;

    public static bool IsFont(string path) => FontTypes.Contains(Path.GetExtension(path));

    public static void Walk(string source, bool recursive, WalkResult into, CancellationToken cancel = default)
    {
        if (File.Exists(source)) { Visit(new FileInfo(source), into); return; }
        if (!Directory.Exists(source)) { into.Offline.Add(source); return; }
        var pending = new Stack<string>([source]);
        while (pending.TryPop(out var dir))
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                foreach (var e in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                {
                    if (e is DirectoryInfo d)
                    {
                        // Junctions and links are skipped: they are how loops happen, and a real target can be added itself.
                        if (recursive && (d.Attributes & FileAttributes.ReparsePoint) == 0 || recursive && d.LinkTarget is null && (d.Attributes & Placeholder) == 0) pending.Push(d.FullName);
                    }
                    else Visit((FileInfo)e, into);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (dir == source && !Directory.Exists(source)) into.Offline.Add(source); else into.Unreadable.Add(dir);
            }
        }
    }

    private static void Visit(FileInfo f, WalkResult into)
    {
        var ext = f.Extension;
        if (ArchiveTypes.Contains(ext)) { into.Archives.Add(f.FullName); return; }
        if (OldTypes.Contains(ext)) { into.Unsupported.Add(f.FullName); return; }
        if (!FontTypes.Contains(ext)) return;
        if ((f.Attributes & Placeholder) != 0) { into.OnlineOnly.Add(f.FullName); return; }
        into.Fonts[f.FullName] = new FoundFile(f.FullName, f.Length, f.LastWriteTimeUtc.Ticks);
    }
}
