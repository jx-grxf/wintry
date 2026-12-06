using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Wintry.Platform;

internal sealed class TrayIcon : IDisposable
{
    public const uint Message = 0x8001;
    private readonly nint hwnd;
    private readonly nint icon;
    private bool added;
    private const uint Id = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Callback;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconIdentifier
    {
        public uint Size;
        public nint Window;
        public uint Id;
        public Guid Guid;
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(uint message, ref IconData data);
    [DllImport("shell32")] private static extern int Shell_NotifyIconGetRect(ref IconIdentifier id, out PixelRect rect);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint LoadImage(nint instance, string name, uint type, int width, int height, uint flags);
    [DllImport("user32")] private static extern bool DestroyIcon(nint icon);
    [DllImport("user32")] private static extern nint CreatePopupMenu();
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(nint menu, uint flags, nuint id, string? text);
    [DllImport("user32")] private static extern uint TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint options);
    [DllImport("user32")] private static extern bool DestroyMenu(nint menu);

    public TrayIcon(nint hwnd)
    {
        this.hwnd = hwnd;
        icon = LoadImage(0, Path.Combine(AppContext.BaseDirectory, "Assets", "Wintry.ico"), 1, 0, 0, 0x0050);
        if (icon == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Wintry's tray icon could not be loaded.");
        Add();
    }

    private IconData Data() => new()
    {
        Size = (uint)Marshal.SizeOf<IconData>(), Window = hwnd, Id = Id, Icon = icon, Version = 4,
        Tip = "Wintry", Info = "", InfoTitle = "", Flags = 1 | 2 | 4 | 0x80, Callback = Message
    };

    public void Add()
    {
        var data = Data();
        added = Shell_NotifyIcon(0, ref data);
        if (added)
            Shell_NotifyIcon(4, ref data);
    }

    public void SetTip(string tip)
    {
        var data = Data();
        data.Tip = tip;
        Shell_NotifyIcon(1, ref data);
    }

    public PixelRect? Bounds()
    {
        var id = new IconIdentifier { Size = (uint)Marshal.SizeOf<IconIdentifier>(), Window = hwnd, Id = Id };
        return Shell_NotifyIconGetRect(ref id, out var rect) == 0 ? rect : null;
    }

    public uint ShowMenu(bool paused)
    {
        if (!Native.GetCursorPos(out var point))
            return 0;
        var menu = CreatePopupMenu();
        if (menu == 0)
            return 0;
        try
        {
            AppendMenu(menu, 0, 1, "Open Wintry");
            AppendMenu(menu, 0, 2, paused ? "Resume" : "Pause");
            AppendMenu(menu, 0, 3, "Settings");
            AppendMenu(menu, 0x0800, 0, null);
            AppendMenu(menu, 0, 4, "Quit");
            Native.SetForegroundWindow(hwnd);
            return TrackPopupMenuEx(menu, 0x0102, point.X, point.Y, hwnd, 0);
        }
        finally
        {
            Native.PostMessage(hwnd, 0, 0, 0);
            DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        var data = Data();
        if (added)
            Shell_NotifyIcon(2, ref data);
        DestroyIcon(icon);
    }
}
