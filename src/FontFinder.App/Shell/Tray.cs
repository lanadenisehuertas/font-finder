using System.Runtime.InteropServices;

namespace FontFinder.App.Shell;

/// <summary>The notification-area icon. It is how the palette comes back when no shortcut is available.</summary>
internal sealed class Tray(IntPtr hwnd) : IDisposable
{
    public const int Message = 0x8001;
    private IntPtr _icon;

    public void Add()
    {
        if (_icon == 0) _icon = Native.LoadImage(Native.GetModuleHandle(null), 32512, 1, 0, 0, 0x40);
        var d = Data(); d.Flags = 1 | 2 | 4 | 0x80; d.CallbackMessage = Message; d.Icon = _icon; d.Tip = "Font Finder";
        if (!Native.Shell_NotifyIcon(0, ref d)) Native.Shell_NotifyIcon(1, ref d);
    }

    private Native.NotifyIconData Data() => new() { Size = Marshal.SizeOf<Native.NotifyIconData>(), Hwnd = hwnd, Id = 1, Tip = "", Info = "", InfoTitle = "" };
    public void Dispose() { var d = Data(); Native.Shell_NotifyIcon(2, ref d); if (_icon != 0) Native.DestroyIcon(_icon); }
}
