using System.Globalization;
using FontFinder.Core.Library;

namespace FontFinder.App.Shell;

/// <summary>Remembers where the palette sat on each monitor and brings it back when a monitor goes away. Works in physical pixels.</summary>
internal sealed class Placement(LibraryStore library, IntPtr hwnd)
{
    private const int DefaultWidth = 380, DefaultHeight = 760, Margin = 16;

    private static string Key(Native.MonitorInfo m) => $"place:{m.Device}:{m.Monitor.Width}x{m.Monitor.Height}";

    public void Save(int? expandedHeight = null, int? normalWidth = null)
    {
        if (!Native.GetWindowRect(hwnd, out var r)) return;
        var monitor = Native.MonitorFromWindow(hwnd, 2); var m = Native.Info(monitor); var s = Native.Scale(monitor);
        // Size is kept in logical units and position relative to the work area, so a new scale does not distort either.
        var w = normalWidth ?? r.Width; var h = expandedHeight ?? r.Height;
        library.Set(Key(m), string.Create(CultureInfo.InvariantCulture, $"{(r.Left - m.Work.Left) / s:0.#},{(r.Top - m.Work.Top) / s:0.#},{w / s:0.#},{h / s:0.#}"));
        library.Set("place:last", m.Device);
    }

    public void Restore()
    {
        var last = library.Get("place:last");
        var monitor = Find(last);
        var m = Native.Info(monitor); var s = Native.Scale(monitor);
        double x = m.Work.Width / s - DefaultWidth - Margin, y = Margin, w = DefaultWidth, h = Math.Min(DefaultHeight, m.Work.Height / s - 2 * Margin);
        if (library.Get(Key(m))?.Split(',') is { Length: 4 } p && p.All(v => double.TryParse(v, CultureInfo.InvariantCulture, out _)))
        {
            var v = p.Select(t => double.Parse(t, CultureInfo.InvariantCulture)).ToArray();
            (x, y, w, h) = (v[0], v[1], v[2], v[3]);
        }
        Set(m, m.Work.Left + (int)(x * s), m.Work.Top + (int)(y * s), (int)(w * s), (int)(h * s));
    }

    /// <summary>Moves the window only when part of its title bar can no longer be reached.</summary>
    public void Rescue()
    {
        if (!Native.GetWindowRect(hwnd, out var r)) return;
        var m = Native.Info(Native.MonitorFromRect(r, 2));
        if (r.Left >= m.Work.Left - r.Width / 2 && r.Right <= m.Work.Right + r.Width / 2 && r.Top >= m.Work.Top - 4 && r.Top <= m.Work.Bottom - 40) return;
        Set(m, r.Left, r.Top, r.Width, r.Height);
    }

    /// <summary>Changes the width in place, keeping the window inside its work area.</summary>
    public void Resize(int width, int height)
    {
        Native.GetWindowRect(hwnd, out var r);
        var m = Native.Info(Native.MonitorFromWindow(hwnd, 2));
        // Grow towards the side that has room, so the canvas edge the palette was docked to stays put.
        var left = r.Right > m.Work.Right - 60 || r.Left + width > m.Work.Right ? r.Right - width : r.Left;
        Set(m, left, r.Top, width, height);
    }

    private void Set(Native.MonitorInfo m, int x, int y, int w, int h)
    {
        w = Math.Min(w, m.Work.Width); h = Math.Min(h, m.Work.Height);
        x = Math.Clamp(x, m.Work.Left, m.Work.Right - w); y = Math.Clamp(y, m.Work.Top, m.Work.Bottom - h);
        Native.SetWindowPos(hwnd, 0, x, y, w, h, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    private static IntPtr Find(string? device)
    {
        IntPtr found = 0;
        EnumProc each = (IntPtr h, IntPtr _, IntPtr _, IntPtr _) => { if (Native.Info(h).Device == device) { found = h; return false; } return true; };
        if (device is not null) EnumDisplayMonitors(0, 0, each, 0);
        return found != 0 ? found : Native.MonitorFromPoint(default, 1);
    }
    private delegate bool EnumProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EnumProc each, IntPtr data);
}
