using System.Runtime.InteropServices;

namespace Wintry.Platform;

internal enum ScreenEdge { Top, Bottom, Left, Right }

internal sealed record Taskbar(nint Handle, MonitorInfo Monitor, PixelRect Bounds, ScreenEdge Edge, bool AutoHide)
{
    public bool IsVisible => Native.IsWindowVisible(Handle) && Bounds.Intersects(Monitor.Pixels) &&
        (Edge is ScreenEdge.Top or ScreenEdge.Bottom
            ? Math.Min(Bounds.Bottom, Monitor.Pixels.Bottom) - Math.Max(Bounds.Top, Monitor.Pixels.Top)
            : Math.Min(Bounds.Right, Monitor.Pixels.Right) - Math.Max(Bounds.Left, Monitor.Pixels.Left)) > (AutoHide ? 3 : 0);

    public PixelRect Strip(int depth)
    {
        var m = Monitor.Pixels;
        return Edge switch
        {
            ScreenEdge.Top => new(m.Left, m.Top, m.Right, Math.Min(m.Bottom, m.Top + Bounds.Height + depth)),
            ScreenEdge.Bottom => new(m.Left, Math.Max(m.Top, m.Bottom - Bounds.Height - depth), m.Right, m.Bottom),
            ScreenEdge.Left => new(m.Left, m.Top, Math.Min(m.Right, m.Left + Bounds.Width + depth), m.Bottom),
            _ => new(Math.Max(m.Left, m.Right - Bounds.Width - depth), m.Top, m.Right, m.Bottom)
        };
    }
}

internal static class TaskbarLocator
{
    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public uint Size;
        public nint Window;
        public uint Callback, Edge;
        public PixelRect Rect;
        public nint Param;
    }

    [DllImport("shell32")] private static extern nuint SHAppBarMessage(uint message, ref AppBarData data);

    public static Taskbar[] Locate(MonitorInfo[] monitors)
    {
        var bars = new List<Taskbar>();
        Add(Native.FindWindow("Shell_TrayWnd", null));
        for (nint hwnd = 0; (hwnd = Native.FindWindowEx(0, hwnd, "Shell_SecondaryTrayWnd", null)) != 0;)
            Add(hwnd);
        return bars.ToArray();

        void Add(nint hwnd)
        {
            if (hwnd == 0 || !Native.GetWindowRect(hwnd, out var rect) || rect.Width <= 0 || rect.Height <= 0)
                return;
            var monitor = monitors.MaxBy(m => Overlap(m.Pixels, rect));
            if (monitor is not null && Overlap(monitor.Pixels, rect) == 0)
                monitor = monitors.MinBy(m => Distance(m.Pixels, rect));
            if (monitor is null)
                return;
            var bounds = monitor.Pixels;
            var edge = rect.Width > rect.Height
                ? (rect.Top + rect.Bottom < bounds.Top + bounds.Bottom ? ScreenEdge.Top : ScreenEdge.Bottom)
                : (rect.Left + rect.Right < bounds.Left + bounds.Right ? ScreenEdge.Left : ScreenEdge.Right);
            var appBar = new AppBarData
            {
                Size = (uint)Marshal.SizeOf<AppBarData>(), Window = hwnd, Rect = bounds,
                Edge = edge switch { ScreenEdge.Left => 0u, ScreenEdge.Top => 1u, ScreenEdge.Right => 2u, _ => 3u }
            };
            bool autoHide = (nint)SHAppBarMessage(0x0B, ref appBar) == hwnd || (SHAppBarMessage(4, ref appBar) & 1) != 0;
            bars.Add(new(hwnd, monitor, rect, edge, autoHide));
        }
    }

    private static long Overlap(PixelRect a, PixelRect b) =>
        (long)Math.Max(0, Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left)) *
        Math.Max(0, Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top));

    private static double Distance(PixelRect a, PixelRect b)
    {
        double x = Math.Max(0, Math.Max(a.Left - b.Right, b.Left - a.Right));
        double y = Math.Max(0, Math.Max(a.Top - b.Bottom, b.Top - a.Bottom));
        return x * x + y * y;
    }
}
