using System.Runtime.InteropServices;
using Wintry.Core;

namespace Wintry.Platform;

internal static class FullScreenMonitor
{
    private const long WsCaption = 0x00C00000;
    private const long WsMaximize = 0x01000000;
    private const long ExTopmost = 0x00000008;
    private const long ExTransparent = 0x00000020;
    private const long ExToolWindow = 0x00000080;
    private const long ExLayered = 0x00080000;
    private const long ExNoRedirectionBitmap = 0x00200000;
    private const long ExNoActivate = 0x08000000;
    private const uint LwaColorKey = 0x1, LwaAlpha = 0x2;

    // Shell surfaces, popups and input helpers that can cover a whole monitor without being an app.
    private static readonly HashSet<string> IgnoredClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "Windows.UI.Core.CoreWindow", "Xaml_WindowedPopupClass", "MultitaskingViewFrame",
        "Windows.UI.Input.InputSite.WindowClass", "XamlExplorerHostIslandWindow",
        "TopLevelWindowForOverflowXamlIsland", "NotifyIconOverflowWindow", "ForegroundStaging",
        "Shell_InputSwitchTopLevelWindow", "EdgeUiInputTopWndClass", "EdgeUiInputWndClass",
        "ThumbnailDeviceHelperWnd", "Windows.Internal.Shell.TabProxyWindow", "SysShadow",
        "tooltips_class32", "#32768", "IME", "MSCTFIME UI", "Ghost", "Snipping Tool Overlay"
    };

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint hwnd, char[] buffer, int maxCount);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint hwnd, char[] buffer, int maxCount);

    [DllImport("user32")]
    private static extern int GetWindowTextLength(nint hwnd);

    [DllImport("user32")]
    private static extern bool GetLayeredWindowAttributes(nint hwnd, out uint key, out byte alpha, out uint flags);

    [DllImport("user32")]
    private static extern nint MonitorFromWindow(nint hwnd, uint flags);

    public static int NotificationState() => Native.SHQueryUserNotificationState(out int state) == 0 ? state : 0;

    public static FullScreenResult Evaluate(nint foreground, MonitorInfo[] monitors)
    {
        if (monitors.Length == 0)
            return FullScreenResult.None;

        int notificationState = NotificationState();
        var coreMonitors = new FullScreenMonitorInfo[monitors.Length];
        for (int i = 0; i < monitors.Length; i++)
        {
            var p = monitors[i].Pixels;
            coreMonitors[i] = new(monitors[i].Handle, new(p.Left, p.Top, p.Right, p.Bottom));
        }

        if (notificationState == FullScreenPolicy.NotificationD3DFullScreen)
            return FullScreenPolicy.Evaluate(notificationState, coreMonitors, []);

        var candidates = new List<FullScreenWindowCandidate>();
        var classBuffer = new char[128];
        int ownPid = Environment.ProcessId;

        // EnumWindows walks top-level windows from the top of the z-order down, which the policy relies on.
        Native.EnumWindows((hwnd, _) =>
        {
            if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd))
                return true;
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == ownPid)
                return true;
            if (Native.DwmGetWindowAttribute(hwnd, 14, out int cloaked, 4) == 0 && cloaked != 0)
                return true;
            if (Native.DwmGetWindowAttribute(hwnd, 9, out PixelRect rect, 16) != 0 &&
                !Native.GetWindowRect(hwnd, out rect))
                return true;
            if (rect.Width < 320 || rect.Height < 200)
                return true;

            long style = Native.GetWindowLongPtr(hwnd, -16);
            long exStyle = Native.GetWindowLongPtr(hwnd, -20);
            candidates.Add(new FullScreenWindowCandidate(
                hwnd,
                new FullScreenRect(rect.Left, rect.Top, rect.Right, rect.Bottom),
                (style & WsCaption) == WsCaption,
                (style & WsMaximize) != 0,
                IsIgnored(hwnd, exStyle, classBuffer),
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

    private static bool IsIgnored(nint hwnd, long exStyle, char[] classBuffer)
    {
        // Click-through, tool and no-activate windows are overlays (Game Bar, GPU overlays, VM helpers),
        // never the app the user is watching.
        if ((exStyle & (ExTransparent | ExToolWindow | ExNoActivate)) != 0)
            return true;
        // Modern app windows also use WS_EX_NOREDIRECTIONBITMAP, so it only marks an overlay when the
        // window is also layered or pinned topmost.
        if ((exStyle & ExNoRedirectionBitmap) != 0 && (exStyle & (ExLayered | ExTopmost)) != 0)
            return true;
        if ((exStyle & ExLayered) != 0 && IsSeeThrough(hwnd))
            return true;

        string className = ClassName(hwnd, classBuffer);
        if (IgnoredClasses.Contains(className) ||
            className.StartsWith("Prl", StringComparison.OrdinalIgnoreCase) ||
            className.Contains("Parallels", StringComparison.OrdinalIgnoreCase))
            return true;
        // Background helper windows have no title; full-screen videos, games and slide shows do.
        return GetWindowTextLength(hwnd) == 0;
    }

    private static bool IsSeeThrough(nint hwnd)
    {
        // Per-pixel layered windows (UpdateLayeredWindow) don't report attributes; they are overlays.
        if (!GetLayeredWindowAttributes(hwnd, out _, out byte alpha, out uint flags))
            return true;
        return (flags & LwaColorKey) != 0 || (flags & LwaAlpha) != 0 && alpha < 128;
    }

    private static string ClassName(nint hwnd, char[] buffer)
    {
        int length = GetClassName(hwnd, buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : "";
    }

    public static string Describe(nint hwnd)
    {
        if (hwnd == 0)
            return "none";
        var buffer = new char[256];
        string className = ClassName(hwnd, buffer);
        int length = GetWindowText(hwnd, buffer, buffer.Length);
        string title = length > 0 ? new string(buffer, 0, length) : "";
        Native.GetWindowThreadProcessId(hwnd, out uint pid);
        return $"0x{hwnd:X} class '{className}' title '{title}' pid {pid}";
    }
}
