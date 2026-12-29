using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace FontFinder.Core.Index;

public enum Removal { Allowed, WindowsFont, NoRecycleBin, Gone }
public sealed record RemovalResult(List<string> Removed, List<(string Path, string Reason)> Failed);

/// <summary>
/// The only code in Font Finder that touches a font file. It runs after the user has confirmed an exact list,
/// moves files to the Recycle Bin and never deletes for good. Fonts in the Windows folder are refused.
/// </summary>
public static class FontRemover
{
    private const string PerUser = @"Software\Microsoft\Windows NT\CurrentVersion\Fonts";
    public static string WindowsFolder => Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
    public static string UserFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts");

    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
    public static bool IsWindows(string path) => path.StartsWith(Windows, StringComparison.OrdinalIgnoreCase);

    /// <summary>Windows reports some installed fonts in capitals. This is the name as it is written on disk.</summary>
    public static string RealName(string path)
    {
        try { return Directory.EnumerateFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path)).FirstOrDefault() is { } f ? Path.GetFileName(f) : Path.GetFileName(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return Path.GetFileName(path); }
    }

    public static Removal Check(string path)
    {
        if (!File.Exists(path)) return Removal.Gone;
        var full = Path.GetFullPath(path);
        if (IsWindows(full)) return Removal.WindowsFont;
        // A network or removable drive has no Recycle Bin, so removing there could not be undone.
        try { return !full.StartsWith(@"\\") && new DriveInfo(Path.GetPathRoot(full)!).DriveType == DriveType.Fixed ? Removal.Allowed : Removal.NoRecycleBin; }
        catch (ArgumentException) { return Removal.NoRecycleBin; }
    }

    public static RemovalResult Remove(IReadOnlyList<string> paths)
    {
        var result = new RemovalResult([], []);
        // The shell wants a single-threaded apartment for file operations.
        var work = new Thread(() =>
        {
            var touched = false;
            foreach (var path in paths)
            {
                if (Check(path) is not Removal.Allowed) { result.Failed.Add((path, "it cannot be moved to the Recycle Bin")); continue; }
                var names = Registered(path);
                // Windows keeps an installed font open until it is told to let go.
                if (names.Count > 0) { touched = true; for (var i = 0; i < 16 && RemoveFontResource(path, 0, 0); i++) { } }
                // The Windows font cache may look at the file for a moment after it is let go.
                var gone = Recycle(path); for (var i = 0; i < 6 && !gone && names.Count > 0; i++) { Thread.Sleep(500); gone = Recycle(path); }
                if (gone) { Unregister(names); result.Removed.Add(path); }
                else { if (names.Count > 0) AddFontResource(path, 0, 0); result.Failed.Add((path, "another app is using it")); }
            }
            if (touched) SendNotifyMessage(0xFFFF, 0x1D, 0, 0);
        });
        work.SetApartmentState(ApartmentState.STA); work.Start(); work.Join();
        return result;
    }

    /// <summary>The names under which this file is installed for the current user.</summary>
    private static List<string> Registered(string path)
    {
        using var key = Registry.CurrentUser.OpenSubKey(PerUser);
        return key is null ? [] : [.. key.GetValueNames().Where(n => key.GetValue(n) is string v && string.Equals(Path.IsPathRooted(v) ? v : Path.Combine(UserFolder, v), path, StringComparison.OrdinalIgnoreCase))];
    }

    private static void Unregister(List<string> names)
    {
        if (names.Count == 0) return;
        using var key = Registry.CurrentUser.OpenSubKey(PerUser, true);
        foreach (var n in names) key?.DeleteValue(n, false);
    }

    private static bool Recycle(string path)
    {
        // Undo, no questions, no error windows, but refuse rather than delete for good.
        var op = new FileOperation { Kind = 3, From = path + "\0\0", Flags = 0x40 | 0x10 | 0x400 | 0x4 | 0x4000 };
        return SHFileOperation(ref op) == 0 && !op.Aborted && !File.Exists(path);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileOperation { public IntPtr Window; public uint Kind; public string From; public string? To; public ushort Flags; [MarshalAs(UnmanagedType.Bool)] public bool Aborted; public IntPtr Names; public string? Title; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHFileOperation(ref FileOperation op);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, EntryPoint = "RemoveFontResourceExW")] private static extern bool RemoveFontResource(string path, uint flags, IntPtr reserved);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, EntryPoint = "AddFontResourceExW")] private static extern int AddFontResource(string path, uint flags, IntPtr reserved);
    [DllImport("user32.dll", EntryPoint = "SendNotifyMessageW")] private static extern bool SendNotifyMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
}
