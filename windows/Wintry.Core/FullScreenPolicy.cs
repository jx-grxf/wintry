namespace Wintry.Core;

public readonly record struct FullScreenRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

public readonly record struct FullScreenMonitorInfo(nint Handle, FullScreenRect Pixels);

public readonly record struct FullScreenWindowCandidate(
    nint Handle,
    FullScreenRect Rect,
    bool HasCaption,
    bool IsMaximized,
    bool IsIgnored,
    bool IsForeground);

public readonly record struct FullScreenResult(bool PauseAll, HashSet<nint> SuppressedMonitors)
{
    public static FullScreenResult None { get; } = new(false, []);

    public bool Suppresses(nint monitorHandle) => PauseAll || SuppressedMonitors.Contains(monitorHandle);

    public bool EquivalentTo(FullScreenResult other) =>
        PauseAll == other.PauseAll && SuppressedMonitors.SetEquals(other.SuppressedMonitors);
}

/// <summary>
/// Pure full-screen suppression policy shared by Windows runtime and unit tests:
/// - Exclusive Direct3D full-screen games pause all monitors (0% GPU/CPU overhead).
/// - Borderless full-screen videos, browsers, or presentations suppress only the covered monitor(s).
/// </summary>
public static class FullScreenPolicy
{
    public const int NotificationBusy = 2;
    public const int NotificationD3DFullScreen = 3;
    public const int NotificationPresentationMode = 4;

    public static FullScreenResult Evaluate(
        int notificationState,
        ReadOnlySpan<FullScreenMonitorInfo> monitors,
        ReadOnlySpan<FullScreenWindowCandidate> windows,
        nint foregroundMonitor = 0)
    {
        if (monitors.IsEmpty)
            return FullScreenResult.None;

        if (notificationState == NotificationD3DFullScreen)
        {
            var all = new HashSet<nint>(monitors.Length);
            foreach (var m in monitors)
                all.Add(m.Handle);
            return new FullScreenResult(true, all);
        }

        const int edgeTolerance = 2;
        var suppressed = new HashSet<nint>();

        foreach (var w in windows)
        {
            if (w.IsIgnored)
                continue;
            // A normal maximized window (even with an auto-hidden taskbar) has both WS_CAPTION and WS_MAXIMIZE.
            if (w.HasCaption && w.IsMaximized)
                continue;

            foreach (var m in monitors)
            {
                if (Covers(w.Rect, m.Pixels, edgeTolerance))
                    suppressed.Add(m.Handle);
            }
        }

        // Presentation mode or QUNS_BUSY when no borderless window matched directly:
        // suppress the foreground monitor rather than blanking unrelated displays.
        if (suppressed.Count == 0 && notificationState is NotificationBusy or NotificationPresentationMode)
        {
            if (foregroundMonitor != 0)
                suppressed.Add(foregroundMonitor);
            else
                foreach (var m in monitors)
                    suppressed.Add(m.Handle);
        }

        return new FullScreenResult(false, suppressed);
    }

    private static bool Covers(FullScreenRect window, FullScreenRect monitor, int tolerance) =>
        window.Left <= monitor.Left + tolerance &&
        window.Top <= monitor.Top + tolerance &&
        window.Right >= monitor.Right - tolerance &&
        window.Bottom >= monitor.Bottom - tolerance;
}
