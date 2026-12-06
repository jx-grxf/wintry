using Wintry.Core;

namespace Wintry.Platform;

internal sealed class WindowTracker : IDisposable
{
    private readonly Native.WinEventProc callback;
    private readonly nint[] hooks;
    private readonly Timer timer;
    private readonly object gate = new();
    private long fastUntil;
    private bool fastPolling;
    private MonitorInfo[] monitors = [];
    private Dictionary<nint, (TrackedWindow[] Windows, int Generation)> windows = [];
    private (nint Id, PixelRect Frame)[] previous = [];
    private int generation;
    private nint foreground;
    private volatile bool enabled;

    public WindowTracker()
    {
        callback = OnEvent;
        hooks =
        [
            Native.SetWinEventHook(3, 3, 0, callback, 0, 0, 2),
            Native.SetWinEventHook(0x000A, 0x000B, 0, callback, 0, 0, 2),
            Native.SetWinEventHook(0x800B, 0x800B, 0, callback, 0, 0, 2)
        ];
        timer = new Timer(_ => Poll());
    }

    public void Configure(MonitorInfo[] displays, bool track)
    {
        lock (gate)
        {
            if (!ReferenceEquals(monitors, displays) || enabled != track)
            {
                monitors = displays;
                previous = [];
                windows = [];
                generation++;
                enabled = track;
                fastPolling = false;
                timer.Change(track ? 0 : Timeout.Infinite, track ? 500 : Timeout.Infinite);
            }
        }
    }

    public void Hurry()
    {
        if (!enabled)
            return;
        Interlocked.Exchange(ref fastUntil, Environment.TickCount64 + 600);
        if (Volatile.Read(ref fastPolling))
            return;
        lock (gate)
        {
            if (enabled && !fastPolling)
            {
                Volatile.Write(ref fastPolling, true);
                timer.Change(0, 33);
            }
        }
    }

    private void OnEvent(nint hook, uint type, nint hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (objectId == 0 && childId == 0 && enabled &&
            (type != 0x800B || hwnd == Volatile.Read(ref foreground)))
            Hurry();
    }

    public WorldSnapshot WithWindows(WorldSnapshot world, nint monitor, int previousGeneration, WorldSnapshot? previousWorld)
    {
        lock (gate)
        {
            if (windows.TryGetValue(monitor, out var current))
            {
                if (previousGeneration == current.Generation && previousWorld is not null &&
                    ReferenceEquals(world.Settings, previousWorld.Settings) && world.Power == previousWorld.Power &&
                    world.ReduceMotion == previousWorld.ReduceMotion)
                    return previousWorld;
                return world with { Windows = current.Windows, WindowsGeneration = current.Generation };
            }
            return world with { WindowsGeneration = generation };
        }
    }

    private void Poll()
    {
        if (!enabled || !Monitor.TryEnter(gate))
            return;
        try
        {
            if (!enabled)
                return;
            long now = Environment.TickCount64;
            if (fastPolling && now >= Interlocked.Read(ref fastUntil))
            {
                Volatile.Write(ref fastPolling, false);
                timer.Change(500, 500);
            }
            Volatile.Write(ref foreground, Native.GetForegroundWindow());
            var frames = new List<(nint Id, PixelRect Frame)>();
            Native.EnumWindows((hwnd, _) =>
            {
                if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) || Native.GetWindow(hwnd, 4) != 0 ||
                    (Native.GetWindowLongPtr(hwnd, -20) & Native.ToolWindow) != 0)
                    return true;
                Native.GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == Environment.ProcessId || Native.DwmGetWindowAttribute(hwnd, 14, out int cloaked, 4) == 0 && cloaked != 0)
                    return true;
                if (Native.DwmGetWindowAttribute(hwnd, 9, out PixelRect rect, 16) != 0 &&
                    !Native.GetWindowRect(hwnd, out rect))
                    return true;
                if (rect.Width >= 120 && rect.Height >= 60)
                    frames.Add((hwnd, rect));
                return true;
            }, 0);

            if (frames.Count == 0 && previous.Length == 0 && windows.Count != 0 ||
                frames.Count != 0 && frames.SequenceEqual(previous))
                return;
            previous = frames.ToArray();
            generation++;
            foreach (var monitor in monitors)
            {
                var local = new List<(nint Id, DipRect Frame)>();
                foreach (var (id, rect) in frames)
                {
                    if (!monitor.Pixels.Intersects(rect))
                        continue;
                    var dip = monitor.ToDips(rect);
                    if (dip.Width >= 120 && dip.Height >= 60)
                        local.Add((id, dip));
                }
                windows[monitor.Handle] = (WindowOcclusion.Build(local), generation);
            }
        }
        finally
        {
            Monitor.Exit(gate);
        }
    }

    public void Dispose()
    {
        lock (gate)
            enabled = false;
        using var stopped = new ManualResetEvent(false);
        timer.Dispose(stopped);
        stopped.WaitOne();
        foreach (nint hook in hooks)
            if (hook != 0)
                Native.UnhookWinEvent(hook);
    }
}
