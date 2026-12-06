namespace Wintry.Core;

public readonly record struct FullScreenRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public long Area => (long)Math.Max(0, Width) * Math.Max(0, Height);

    public long Overlap(FullScreenRect other) =>
        (long)Math.Max(0, Math.Min(Right, other.Right) - Math.Max(Left, other.Left)) *
        Math.Max(0, Math.Min(Bottom, other.Bottom) - Math.Max(Top, other.Top));
}

public readonly record struct FullScreenMonitorInfo(nint Handle, FullScreenRect Pixels);

/// <summary>A visible top-level window, listed in z-order with the topmost window first.</summary>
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

    /// <summary>Monitor handle to the window that made it full screen; for diagnostics only.</summary>
    public Dictionary<nint, nint>? Windows { get; init; }

    public bool Suppresses(nint monitorHandle) => PauseAll || SuppressedMonitors.Contains(monitorHandle);

    public bool EquivalentTo(FullScreenResult other) =>
        PauseAll == other.PauseAll && SuppressedMonitors.SetEquals(other.SuppressedMonitors);
}

/// <summary>
/// Decides which monitors show a full-screen app:
/// - An exclusive Direct3D game (QUNS_RUNNING_D3D_FULL_SCREEN) pauses every monitor.
/// - Presentation mode (QUNS_PRESENTATION_MODE) suppresses the monitor the presentation runs on.
/// - Otherwise a monitor is suppressed only when the frontmost large app window on it is a
///   borderless window that covers the whole monitor (a video, a browser in F11, a borderless game).
/// QUNS_BUSY is ignored on purpose: Windows 11 reports it for shell popups, notifications, VM
/// helper windows and even Wintry's own click-through overlays, which made everything blink.
/// </summary>
public static class FullScreenPolicy
{
    public const int NotificationBusy = 2;
    public const int NotificationD3DFullScreen = 3;
    public const int NotificationPresentationMode = 4;

    private const int EdgeTolerance = 2;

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

        var suppressed = new HashSet<nint>();
        var culprits = new Dictionary<nint, nint>();
        foreach (var m in monitors)
        {
            long monitorArea = m.Pixels.Area;
            if (monitorArea <= 0)
                continue;
            foreach (var w in windows)
            {
                if (w.IsIgnored)
                    continue;
                // Small or partly visible windows (dialogs, picture-in-picture, sticky notes) float
                // above a full-screen video without ending it, so look past them.
                if (w.Rect.Overlap(m.Pixels) * 2 < monitorArea)
                    continue;
                // The frontmost large window decides. A maximized window keeps its caption, even
                // with an auto-hidden taskbar, so it never counts as full screen.
                if (!(w.HasCaption && w.IsMaximized) && Covers(w.Rect, m.Pixels))
                {
                    suppressed.Add(m.Handle);
                    culprits[m.Handle] = w.Handle;
                }
                break;
            }
        }

        if (suppressed.Count == 0 && notificationState == NotificationPresentationMode)
        {
            if (foregroundMonitor != 0)
                suppressed.Add(foregroundMonitor);
            else
                foreach (var m in monitors)
                    suppressed.Add(m.Handle);
        }

        return new FullScreenResult(false, suppressed) { Windows = culprits };
    }

    private static bool Covers(FullScreenRect window, FullScreenRect monitor) =>
        window.Left <= monitor.Left + EdgeTolerance &&
        window.Top <= monitor.Top + EdgeTolerance &&
        window.Right >= monitor.Right - EdgeTolerance &&
        window.Bottom >= monitor.Bottom - EdgeTolerance;
}

/// <summary>
/// Holds back suppression until a monitor has looked full screen for <paramref name="enterDelayMs"/>,
/// so a popup that covers the screen for one poll can't hide the overlays. Leaving full screen
/// applies at once.
/// </summary>
public sealed class FullScreenStabilizer(long enterDelayMs = 500)
{
    private readonly Dictionary<nint, long> since = [];
    private long pauseSince = -1;

    public void Reset()
    {
        since.Clear();
        pauseSince = -1;
    }

    public FullScreenResult Update(FullScreenResult raw, long nowMs)
    {
        if (raw.PauseAll)
        {
            if (pauseSince < 0)
                pauseSince = nowMs;
        }
        else
            pauseSince = -1;

        foreach (var monitor in since.Keys.Where(m => !raw.SuppressedMonitors.Contains(m)).ToArray())
            since.Remove(monitor);
        var stable = new HashSet<nint>();
        foreach (var monitor in raw.SuppressedMonitors)
        {
            if (!since.TryGetValue(monitor, out long first))
                since[monitor] = first = nowMs;
            if (nowMs - first >= enterDelayMs)
                stable.Add(monitor);
        }

        bool pauseAll = pauseSince >= 0 && nowMs - pauseSince >= enterDelayMs;
        return new FullScreenResult(pauseAll, stable) { Windows = raw.Windows };
    }
}
