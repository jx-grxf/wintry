using System.Runtime.InteropServices;
using Wintry.Core;

namespace Wintry.Platform;

internal static class FullScreenMonitor
{
    private const uint WsCaption = 0x00C00000;
    private const uint WsMaximize = 0x01000000;

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, char[] buffer, int maxCount);

    [DllImport("user32")]
    private static extern nint MonitorFromWindow(nint hwnd, uint flags);

    public static FullScreenResult Evaluate(nint foreground, MonitorInfo[] monitors)
    {
        if (monitors.Length == 0)
            return FullScreenResult.None;

        int notificationState = Native.SHQueryUserNotificationState(out int state) == 0 ? state : 0;
        var coreMonitors = new FullScreenMonitorInfo[monitors.Length];
        for (int i = 0; i < monitors.Length; i++)
        {
            var p = monitors[i].Pixels;
            coreMonitors[i] = new(monitors[i].Handle, new(p.Left, p.Top, p.Right, p.Bottom));
        }

        if (notificationState == FullScreenPolicy.NotificationD3DFullScreen)
            return FullScreenPolicy.Evaluate(notificationState, coreMonitors, []);

        var candidates = new List<FullScreenWindowCandidate>();
        var classBuffer = new char[64];
        int ownPid = Environment.ProcessId;

        Native.EnumWindows((hwnd, _) =>
        {
            if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd))
                return true;
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == ownPid)
                return true;
            if (Native.DwmGetWindowAttribute(hwnd, 14, out int cloaked, 4) == 0 && cloaked != 0)
                return true;

            int len = GetClassName(hwnd, classBuffer, classBuffer.Length);
            string className = len > 0 ? new string(classBuffer, 0, len) : "";
            // Allow UWP ApplicationFrameWindow only if it is actually borderless fullscreen (handled below);
            // always skip desktop shells and taskbars.
            bool ignored = className.Equals("Progman", StringComparison.OrdinalIgnoreCase)
                || className.Equals("WorkerW", StringComparison.OrdinalIgnoreCase)
                || className.Equals("Shell_TrayWnd", StringComparison.OrdinalIgnoreCase)
                || className.Equals("Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase);

            if (ignored)
                return true;

            if (Native.DwmGetWindowAttribute(hwnd, 9, out PixelRect rect, 16) != 0 &&
                !Native.GetWindowRect(hwnd, out rect))
                return true;

            if (rect.Width < 320 || rect.Height < 200)
                return true;

            long style = Native.GetWindowLongPtr(hwnd, -16);
            bool hasCaption = (style & WsCaption) == WsCaption;
            bool isMaximized = (style & WsMaximize) != 0;

            candidates.Add(new FullScreenWindowCandidate(
                hwnd,
                new FullScreenRect(rect.Left, rect.Top, rect.Right, rect.Bottom),
                hasCaption,
                isMaximized,
                false,
                hwnd == foreground));
            return true;
        }, 0);

        nint foregroundMonitor = foreground != 0 ? MonitorFromWindow(foreground, 2) : 0; // MONITOR_DEFAULTTONEAREST
        return FullScreenPolicy.Evaluate(
            notificationState,
            coreMonitors,
            CollectionsMarshal.AsSpan(candidates),
            foregroundMonitor);
    }
}
