using System.IO.Compression;

namespace FontFinder.Core.Index;

/// <summary>Looks inside a downloaded ZIP for fonts, and unpacks only those when the user asks.</summary>
public static class FontArchive
{
    private const int MostFiles = 600; private const long LargestFile = 64L << 20, LargestTotal = 2L << 30;
    /// <summary>Names Windows keeps for devices, whatever the extension.</summary>
    private static readonly System.Text.RegularExpressions.Regex Reserved = new(@"^(CON|PRN|AUX|NUL|COM\d|LPT\d)\s*(\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    private static bool Wanted(ZipArchiveEntry e) => e.Name.Length > 0 && !e.Name.StartsWith("._") && FolderWalker.IsFont(e.Name);
    private static bool Licence(ZipArchiveEntry e) => Path.GetExtension(e.Name).ToLowerInvariant() is ".txt" or ".md" or ".html" && e.Length < 1 << 20;

    /// <summary>How many fonts the archive lists. Zero when it cannot be read, for example while it is still downloading.</summary>
    public static int Count(string zip)
    {
        try { using var a = ZipFile.OpenRead(zip); return a.Entries.Count(Wanted); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return 0; }
    }

    /// <summary>Unpacks fonts and licence texts into a new folder beside the archive. Paths inside the archive are ignored, so nothing can land elsewhere.</summary>
    public static string Extract(string zip)
    {
        var wish = Path.Combine(Path.GetDirectoryName(zip)!, Path.GetFileNameWithoutExtension(zip).TrimEnd(' ', '.')); var folder = wish;
        for (var n = 2; Directory.Exists(folder) || File.Exists(folder); n++) folder = $"{wish} ({n})";
        using var a = ZipFile.OpenRead(zip);
        Directory.CreateDirectory(folder); long all = 0;
        foreach (var e in a.Entries.Where(e => Wanted(e) || Licence(e)).Take(MostFiles))
        {
            var name = string.Join("_", e.Name.Split(Path.GetInvalidFileNameChars())); if (Reserved.IsMatch(name)) name = "_" + name; var to = Path.Combine(folder, name);
            for (var n = 2; File.Exists(to); n++) to = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({n}){Path.GetExtension(name)}");
            using var from = e.Open(); using var file = File.Create(to); var buffer = new byte[81920]; long total = 0;
            for (int read; (read = from.Read(buffer)) > 0;) { if ((total += read) > LargestFile) break; file.Write(buffer, 0, read); }
            if (total > LargestFile) { file.Dispose(); File.Delete(to); }
            // No real font pack is this large. The size is counted while unpacking, because an archive can lie about it.
            else if ((all += total) > LargestTotal) { file.Dispose(); a.Dispose(); Directory.Delete(folder, true); throw new InvalidDataException("This ZIP unpacks to more than 2 GB, so nothing was extracted."); }
        }
        return folder;
    }
}
