using System.Numerics;
using Wintry.Core;
using Wintry.Platform;

namespace Wintry.Engine;

internal enum Feature { Snow, TopLights, TaskbarLights, Pointer, Fireworks }

internal sealed class OverlayManager(D3DContext gpu, SharedState state, WindowTracker tracker, Action<Exception> failed) : IDisposable
{
    private readonly Dictionary<(Feature Kind, nint Id), Entry> surfaces = [];
    private MonitorInfo[] monitors = [];
    private Taskbar[] taskbars = [];
    private nint desktop;
    private long nextDesktopProbe;
    private readonly Dictionary<(Feature Kind, nint Id), long> retryAfter = [];
    private nint lastForeground;
    private bool paused;
    private bool fireworks;
    private float showLength, showIntensity;
    private DateTimeOffset previousTick = DateTimeOffset.Now;
    private DateTimeOffset? lastMidnight;
    private readonly FullScreenStabilizer stabilizer = new(500);
    private FullScreenResult rawFullScreen = FullScreenResult.None;
    private FullScreenResult fullScreen = FullScreenResult.None;
    private long nextFullScreenProbe;
    private int notificationState = -1;
    private bool lastPauseAll;
    private sealed record Entry(OverlaySurface Surface, PixelRect Frame, OverlayPlacement Placement, nint Taskbar, RailState? Rail);
    private sealed class RailState(Taskbar initial, PixelRect strip, DipRect frame)
    {
        private Taskbar current = initial;
        public LightRail Read(WorldSnapshot world) => RailFor(Volatile.Read(ref current), strip, frame, world.Settings.TaskbarLights.BulbSize);

        public bool Update(Taskbar bar)
        {
            if (Volatile.Read(ref current) == bar)
                return false;
            Volatile.Write(ref current, bar);
            return true;
        }
    }

    public bool FireworksRunning => fireworks;
    public double FramesPerSecond => surfaces.Values.Select(e => e.Surface.FramesPerSecond).DefaultIfEmpty().Max();

    public void ReloadDisplays()
    {
        var next = MonitorInfo.Enumerate();
        // WM_SETTINGCHANGE arrives often (and in bursts inside VMs). Only a new monitor layout
        // needs new surfaces; a work-area or refresh-rate change keeps everything on screen.
        if (!SameLayout(monitors, next))
        {
            DebugLog.Write($"Displays changed: {string.Join(", ", next.Select(m => $"{m.Pixels.Width}x{m.Pixels.Height}@{m.Scale:0.##}"))}");
            DisposeSurfaces();
            monitors = next;
            taskbars = [];
            desktop = 0;
            nextDesktopProbe = 0;
            stabilizer.Reset();
        }
        else if (!monitors.SequenceEqual(next))
            monitors = next;
        Tick();
    }

    private static bool SameLayout(MonitorInfo[] a, MonitorInfo[] b) =>
        a.Length == b.Length && a.Zip(b).All(p => p.First.Handle == p.Second.Handle &&
            p.First.Pixels == p.Second.Pixels && p.First.Scale == p.Second.Scale);

    public void ShellRestarted()
    {
        DebugLog.Write("Explorer restarted; rebuilding overlays");
        DisposeSurfaces();
        desktop = 0;
        nextDesktopProbe = 0;
        taskbars = [];
        Tick();
    }

    public void SetPaused(bool value)
    {
        paused = value;
        Tick();
    }

    public void ToggleFireworks(float duration)
    {
        if (fireworks)
        {
            fireworks = false;
            Remove(Feature.Fireworks);
        }
        else
            BeginFireworks(duration, state.Read().Settings.NewYear.Intensity);
        Tick();
    }

    private void BeginFireworks(float length, float intensity)
    {
        fireworks = true;
        showLength = length;
        showIntensity = intensity;
    }

    public void SettingsChanged()
    {
        Tick();
        foreach (var e in surfaces.Values)
            e.Surface.Wake();
    }

    public void CursorMoved(PixelPoint point)
    {
        foreach (var e in surfaces.Values)
            e.Surface.CursorMoved(point);
    }

    public void Tick()
    {
        var world = state.Read();
        var settings = world.Settings;
        var now = DateTimeOffset.Now;
        var trigger = NewYear.NextMidnight(previousTick);
        var localMidnight = new DateTimeOffset(now.Date, TimeZoneInfo.Local.GetUtcOffset(now.Date));
        // A resume just after midnight can miss the timer while the process was suspended.
        if (now is { Month: 1, Day: 1 } && now - localMidnight < TimeSpan.FromMinutes(15))
            trigger = localMidnight;
        if (NewYear.DebugMidnight is { } debug && now >= debug && now - debug < TimeSpan.FromMinutes(15))
            trigger = debug;
        if (now >= trigger && now - trigger < TimeSpan.FromMinutes(15) && lastMidnight != trigger && !world.Power.DisplaysAsleep)
        {
            lastMidnight = trigger;
            if (settings.NewYear.FireworksAtMidnight && !paused && !world.ReduceMotion)
                BeginFireworks(settings.NewYear.ShowLength, settings.NewYear.Intensity);
        }
        if (fireworks && world.ReduceMotion)
        {
            fireworks = false;
            Remove(Feature.Fireworks);
        }
        previousTick = now;
        if (fireworks && surfaces.Any(p => p.Key.Kind == Feature.Fireworks) &&
            surfaces.Where(p => p.Key.Kind == Feature.Fireworks).All(p => p.Value.Surface.Finished))
        {
            fireworks = false;
            Remove(Feature.Fireworks);
        }

        taskbars = settings.TaskbarLights.Enabled || taskbars.Length == 0 ? TaskbarLocator.Locate(monitors) : taskbars;
        var foreground = Native.GetForegroundWindow();
        UpdateFullScreen(settings.ShowInFullScreenApps, foreground);
        bool pauseAll = paused || world.Power.DisplaysAsleep || fullScreen.PauseAll;
        if (pauseAll != lastPauseAll)
        {
            DebugLog.Write($"Overlays {(pauseAll ? "paused" : "running")} (user pause {paused}, displays asleep {world.Power.DisplaysAsleep}, " +
                $"exclusive full screen {fullScreen.PauseAll})");
            lastPauseAll = pauseAll;
        }
        tracker.Configure(monitors, !pauseAll && settings.Snow.Enabled && settings.Snow.SettleOnWindows &&
            settings.Snow.Placement != OverlayPlacement.Desktop);

        if (desktop != 0 && !Native.IsWindow(desktop))
        {
            DisposeSurfaces();
            desktop = 0;
            nextDesktopProbe = 0;
        }
        long uptime = Environment.TickCount64;
        if (desktop == 0 && uptime >= nextDesktopProbe &&
            (settings.Snow.Enabled && settings.Snow.Placement == OverlayPlacement.Desktop ||
            settings.TopLights.Enabled && settings.TopLights.Placement == OverlayPlacement.Desktop ||
            settings.TaskbarLights.Enabled && settings.TaskbarLights.Placement == OverlayPlacement.Desktop))
        {
            nextDesktopProbe = uptime + 5000;
            desktop = OverlayWindow.FindDesktopParent();
            DebugLog.Write(desktop != 0 ? $"Desktop layer found: 0x{desktop:X}" : "Desktop layer not found; retrying in 5 s");
            if (desktop != 0)
                foreach (var key in surfaces.Where(pair => pair.Value.Placement == OverlayPlacement.Desktop).Select(pair => pair.Key).ToArray())
                {
                    surfaces[key].Surface.Dispose();
                    surfaces.Remove(key);
                }
        }

        var wanted = new HashSet<(Feature, nint)>();
        foreach (var m in monitors)
        {
            var bar = taskbars.FirstOrDefault(b => b.Monitor.Handle == m.Handle);
            var barHandle = bar?.Handle ?? Native.FindWindow("Shell_TrayWnd", null);
            if (settings.Snow.Enabled || surfaces.ContainsKey((Feature.Snow, m.Handle)))
                Ensure(Feature.Snow, m, m.Pixels, settings.Snow.Placement, barHandle, null,
                    (f, _) => new SnowScene(f, bar?.Edge == ScreenEdge.Top ? bar.Bounds.Height / m.Scale : 0,
                        settings.Snow.Placement != OverlayPlacement.Desktop));
            if (settings.TopLights.Enabled)
            {
                int depth = Math.Min(m.Pixels.Height, (int)Math.Ceiling(120 * m.Scale));
                Ensure(Feature.TopLights, m, m.Pixels with { Bottom = m.Pixels.Top + depth },
                    settings.TopLights.Placement, barHandle, null,
                    (f, _) => new LightsScene(f, _ => new(new(0, f.Height - 6), new(f.Width, f.Height - 6), new(0, -1)),
                        w => w.Settings.TopLights));
            }
            if (settings.TaskbarLights.Enabled && bar is { IsVisible: true })
            {
                var strip = bar.Strip((int)Math.Ceiling(120 * m.Scale));
                Ensure(Feature.TaskbarLights, m, strip, settings.TaskbarLights.Placement, bar.Handle, bar,
                    (f, rail) => new LightsScene(f, w => rail!.Read(w), w => w.Settings.TaskbarLights));
            }
            if (settings.Pointer.Enabled && !world.ReduceMotion)
                Ensure(Feature.Pointer, m, m.Pixels, OverlayPlacement.AboveEverything, barHandle, null, (f, _) => new PointerScene(f));
            if (fireworks && !world.ReduceMotion)
                Ensure(Feature.Fireworks, m, m.Pixels, OverlayPlacement.AboveEverything, barHandle, null,
                    (f, _) => new FireworksScene(f, showLength, showIntensity));
        }

        foreach (var key in surfaces.Keys.Where(k => !wanted.Contains(k) || k.Kind == Feature.Snow &&
                     !settings.Snow.Enabled && surfaces[k].Surface.Finished).ToArray())
        {
            surfaces[key].Surface.Dispose();
            surfaces.Remove(key);
        }

        if (foreground != lastForeground)
        {
            lastForeground = foreground;
            foreach (var e in surfaces.Values)
                e.Surface.Restack();
        }

        void Ensure(Feature kind, MonitorInfo m, PixelRect rect, OverlayPlacement placement,
            nint taskbar, Taskbar? rail, Func<DipRect, RailState?, IScene> create)
        {
            var key = (kind, m.Handle);
            wanted.Add(key);
            if (retryAfter.TryGetValue(key, out long retry) && uptime < retry)
                return;
            if (surfaces.TryGetValue(key, out var broken) && broken.Surface.Faulted)
            {
                DebugLog.Write($"{kind} overlay on monitor 0x{m.Handle:X} stopped after a renderer error; retrying in 5 s");
                broken.Surface.Dispose();
                surfaces.Remove(key);
                retryAfter[key] = uptime + 5000;
                return;
            }
            if (!surfaces.TryGetValue(key, out var e) || e.Frame != rect || e.Placement != placement ||
                e.Taskbar != taskbar)
            {
                if (kind == Feature.Snow && !settings.Snow.Enabled)
                {
                    wanted.Remove(key);
                    return;
                }
                e?.Surface.Dispose();
                surfaces.Remove(key);
                var shape = new DipRect(0, 0, rect.Width / m.Scale, rect.Height / m.Scale);
                try
                {
                    var railState = rail is null ? null : new RailState(rail, rect, shape);
                    var surface = new OverlaySurface(gpu, m, rect, placement, taskbar, desktop, state, create(shape, railState),
                        failed, kind == Feature.Snow, kind == Feature.Snow
                            ? (snapshot, generation, previous) => tracker.WithWindows(snapshot, m.Handle, generation, previous) : null);
                    e = new(surface, rect, placement, taskbar, railState);
                    surfaces[key] = e;
                    retryAfter.Remove(key);
                }
                catch (Exception error)
                {
                    DebugLog.Write($"{kind} overlay on monitor 0x{m.Handle:X} couldn't start: {error.Message}");
                    retryAfter[key] = uptime + 5000;
                    failed(error);
                    return;
                }
            }
            if (rail is not null && e.Rail?.Update(rail) == true)
                e.Surface.Wake();
            bool suppressMonitor = pauseAll || fullScreen.Suppresses(m.Handle);
            e.Surface.SetSuppressed(suppressMonitor);
        }
    }

    private void UpdateFullScreen(bool ignore, nint foreground)
    {
        if (ignore || monitors.Length == 0)
        {
            if (fullScreen.PauseAll || fullScreen.SuppressedMonitors.Count > 0)
                DebugLog.Write("Full-screen suppression off (setting)");
            rawFullScreen = fullScreen = FullScreenResult.None;
            stabilizer.Reset();
            return;
        }

        // Tick also runs for every slider step; walking all windows that often buys nothing.
        long now = Environment.TickCount64;
        if (now >= nextFullScreenProbe)
        {
            nextFullScreenProbe = now + 200;
            var raw = FullScreenMonitor.Evaluate(foreground, monitors);
            if (DebugLog.Enabled)
            {
                int quns = FullScreenMonitor.NotificationState();
                if (quns != notificationState)
                {
                    DebugLog.Write($"Notification state {notificationState} -> {quns}");
                    notificationState = quns;
                }
                if (!raw.EquivalentTo(rawFullScreen))
                    DebugLog.Write($"Full-screen candidate: {Describe(raw)}");
            }
            rawFullScreen = raw;
        }

        var stable = stabilizer.Update(rawFullScreen, now);
        if (!stable.EquivalentTo(fullScreen))
            DebugLog.Write($"Full-screen suppression now: {Describe(stable)}");
        fullScreen = stable;
    }

    private static string Describe(FullScreenResult result)
    {
        if (result.PauseAll)
            return "pause all (exclusive Direct3D full screen)";
        if (result.SuppressedMonitors.Count == 0)
            return "none";
        return string.Join("; ", result.SuppressedMonitors.Select(m =>
            $"monitor 0x{m:X} by {(result.Windows?.TryGetValue(m, out var w) == true ? FullScreenMonitor.Describe(w) : "presentation mode")}"));
    }

    private static LightRail RailFor(Taskbar bar, PixelRect strip, DipRect frame, float bulbSize)
    {
        float s = bar.Monitor.Scale;
        // Run the string just outside the taskbar so bulbs hang naturally with
        // gravity and their tips rest along the taskbar edge (matching macOS).
        float lift = 14 + bulbSize * 14;
        return bar.Edge switch
        {
            ScreenEdge.Top => new(new(4, (strip.Bottom - bar.Bounds.Bottom) / s),
                new(frame.Width - 4, (strip.Bottom - bar.Bounds.Bottom) / s), new(0, -1)),
            ScreenEdge.Bottom => new(new(4, (strip.Bottom - bar.Bounds.Top) / s + lift),
                new(frame.Width - 4, (strip.Bottom - bar.Bounds.Top) / s + lift), new(0, -1)),
            ScreenEdge.Left => new(new((bar.Bounds.Right - strip.Left) / s + lift, 6),
                new((bar.Bounds.Right - strip.Left) / s + lift, frame.Height - 6), new(-1, 0)),
            _ => new(new((bar.Bounds.Left - strip.Left) / s - lift, 6),
                new((bar.Bounds.Left - strip.Left) / s - lift, frame.Height - 6), new(1, 0))
        };
    }

    private void Remove(Feature kind)
    {
        foreach (var key in surfaces.Keys.Where(k => k.Kind == kind).ToArray())
        {
            surfaces[key].Surface.Dispose();
            surfaces.Remove(key);
        }
    }

    private void DisposeSurfaces()
    {
        foreach (var e in surfaces.Values)
            e.Surface.Dispose();
        surfaces.Clear();
        retryAfter.Clear();
    }

    public void Dispose() => DisposeSurfaces();
}
