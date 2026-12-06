using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Wintry.Platform;

[StructLayout(LayoutKind.Sequential)]
internal record struct PixelPoint(int X, int Y);

[StructLayout(LayoutKind.Sequential)]
internal record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
    public readonly bool Intersects(PixelRect other) =>
        Left < other.Right && Right > other.Left && Top < other.Bottom && Bottom > other.Top;
}

internal static class Native
{
    public const uint Popup = 0x80000000, Child = 0x40000000;
    public const uint NoActivate = 0x0010, NoMove = 0x0002, NoSize = 0x0001, NoZOrder = 0x0004;
    public const uint ToolWindow = 0x80, Transparent = 0x20, NoRedirectionBitmap = 0x00200000, ExNoActivate = 0x08000000, Layered = 0x00080000;
    public static readonly nint Topmost = -1;
    public static readonly nint NotTopmost = -2;

    public delegate nint WindowProc(nint hwnd, uint message, nuint wParam, nint lParam);
    public delegate bool EnumProc(nint hwnd, nint state);
    public delegate bool MonitorProc(nint monitor, nint hdc, nint rect, nint state);
    public delegate void WinEventProc(nint hook, uint type, nint hwnd, int objectId, int childId, uint thread, uint time);
    public delegate nint MouseProc(int code, nuint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WindowClass
    {
        public uint Size, Style;
        public WindowProc Proc;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public string? MenuName;
        public string Name;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MonitorDetails
    {
        public uint Size;
        public PixelRect Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
    }

    [StructLayout(LayoutKind.Explicit, Size = 220)]
    public struct DisplayMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(184)] public uint Frequency;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PowerStatus
    {
        public byte AcLine, BatteryFlags, BatteryPercent, SystemStatus;
        public uint BatteryLife, BatteryFullLife;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandle(string? name);
    [DllImport("kernel32", SetLastError = true)] public static extern uint WaitForSingleObject(nint handle, uint milliseconds);
    [DllImport("kernel32")] public static extern bool CloseHandle(nint handle);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassEx(ref WindowClass wc);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern nint CreateWindowEx(uint exStyle, string className, string title,
        uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint DefWindowProc(nint hwnd, uint message, nuint wp, nint lp);
    [DllImport("user32")] public static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32")] public static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32", SetLastError = true)] public static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32")] public static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32")] public static extern bool GetWindowRect(nint hwnd, out PixelRect rect);
    [DllImport("user32")] public static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern bool IsWindow(nint hwnd);
    [DllImport("user32")] public static extern bool IsIconic(nint hwnd);
    [DllImport("user32")] public static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32")] public static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] public static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint FindWindow(string className, string? windowName);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint FindWindowEx(nint parent, nint after, string className, string? windowName);
    [DllImport("user32")] public static extern bool EnumWindows(EnumProc proc, nint state);
    [DllImport("user32")] public static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorProc proc, nint state);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfo(nint monitor, ref MonitorDetails info);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettings(string name, int mode, ref DisplayMode settings);
    [DllImport("shcore")] public static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(nint hwnd, uint attribute, out PixelRect value, int size);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(nint hwnd, uint attribute, out int value, int size);
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    [DllImport("user32")] public static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32")] public static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32")] public static extern nint SetWindowsHookExW(int type, MouseProc proc, nint instance, uint thread);
    [DllImport("user32")] public static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] public static extern nint CallNextHookEx(nint hook, int code, nuint wp, nint lp);
    [DllImport("user32")] public static extern bool GetCursorPos(out PixelPoint point);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32", SetLastError = true)] public static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32")] public static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("kernel32")] public static extern bool GetSystemPowerStatus(out PowerStatus status);
    [DllImport("user32")] public static extern nint RegisterPowerSettingNotification(nint hwnd, in Guid setting, uint flags);
    [DllImport("user32")] public static extern bool UnregisterPowerSettingNotification(nint handle);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool SystemParametersInfo(uint action, uint param, out int value, uint flags);
    [DllImport("shell32")] public static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern nint SendMessageTimeout(nint hwnd, uint msg, nuint wp, nint lp,
        uint flags, uint timeout, out nuint result);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string name);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool PostMessage(nint hwnd, uint message, nuint wp, nint lp);

    public static string RegisterClass(string name, WindowProc proc)
    {
        var wc = new WindowClass
        {
            Size = (uint)Marshal.SizeOf<WindowClass>(), Proc = proc, Instance = GetModuleHandle(null), Name = name
        };
        if (RegisterClassEx(ref wc) == 0)
            throw new Win32Exception();
        return name;
    }
}
