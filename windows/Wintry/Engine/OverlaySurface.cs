using Stopwatch = System.Diagnostics.Stopwatch;
using System.Numerics;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Wintry.Core;
using Wintry.Platform;

namespace Wintry.Engine;

internal sealed class OverlaySurface : IDisposable
{
    private static readonly float EnvironmentFps =
        float.TryParse(Environment.GetEnvironmentVariable("WINTRY_MAX_FPS"), global::System.Globalization.CultureInfo.InvariantCulture, out var fps)
        && float.IsFinite(fps) && fps > 0 ? Math.Clamp(fps, 1, 1000) : float.PositiveInfinity;

    private readonly D3DContext gpu;
    private readonly MonitorInfo monitor;
    private readonly PixelRect frame;
    private readonly SharedState state;
    private readonly IScene scene;
    private readonly Func<WorldSnapshot, int, WorldSnapshot?, WorldSnapshot>? worldFor;
    private readonly bool snow;
    private readonly Action<Exception> failed;
    private readonly OverlayWindow window;
    private readonly IDXGISwapChain2 swapChain;
    private readonly IDCompositionTarget compositionTarget;
    private readonly IDCompositionVisual visual;
    private readonly nint latencyHandle;
    private readonly AutoResetEvent changed = new(false);
    private readonly Thread renderThread;
    private ID3D11RenderTargetView? target;
    private volatile bool stopping;
    private volatile bool suppressed = true;
    private bool visible;
    private volatile bool waitingForInput;
    private volatile bool finished;
    private volatile bool faulted;
    private bool cursorWasNear;
    private int width = 1, height = 1;

    public OverlaySurface(D3DContext gpu, MonitorInfo monitor, PixelRect frame, OverlayPlacement placement,
        nint taskbar, nint desktop, SharedState state, IScene scene,
        Action<Exception> failed, bool snow = false,
        Func<WorldSnapshot, int, WorldSnapshot?, WorldSnapshot>? worldFor = null)
    {
        this.gpu = gpu;
        this.monitor = monitor;
        this.frame = frame;
        this.state = state;
        this.scene = scene;
        this.snow = snow;
        this.failed = failed;
        this.worldFor = worldFor;
        window = new(frame, placement, taskbar, desktop);
        try
        {
            lock (gpu.Gate)
            {
                swapChain = gpu.CreateSwapChain(1, 1, true);
                latencyHandle = swapChain.FrameLatencyWaitableObject;
                gpu.Composition.CreateTargetForHwnd(window.Handle, true, out compositionTarget).CheckError();
                gpu.Composition.CreateVisual(out visual).CheckError();
                visual.SetContent(swapChain).CheckError();
                compositionTarget.SetRoot(visual).CheckError();
                gpu.Composition.Commit().CheckError();
            }
        }
        catch
        {
            visual?.Dispose();
            compositionTarget?.Dispose();
            if (latencyHandle != 0)
                Native.CloseHandle(latencyHandle);
            swapChain?.Dispose();
            window.Dispose();
            changed.Dispose();
            throw;
        }
        renderThread = new Thread(Render) { IsBackground = true, Name = "Wintry overlay" };
        renderThread.Start();
    }

    public double FramesPerSecond { get; private set; }
    public bool Finished => finished;
    /// <summary>The render thread stopped after an error; the manager replaces the surface.</summary>
    public bool Faulted => faulted;

    public void SetSuppressed(bool value)
    {
        if (suppressed != value)
        {
            suppressed = value;
            changed.Set();
        }
        if (visible == value)
        {
            visible = !value;
            window.SetVisible(visible);
        }
    }

    public void Wake() => changed.Set();
    public void Restack()
    {
        if (visible)
            window.Restack();
    }

    public void CursorMoved(PixelPoint point)
    {
        if (suppressed || snow || scene is FireworksScene)
            return;
        bool near = scene.WantsWake(LocalCursor(point));
        if (waitingForInput && (near || cursorWasNear))
            Wake();
        cursorWasNear = near;
    }

    private Vector2 LocalCursor(PixelPoint point) =>
        new((point.X - frame.Left) / monitor.Scale, (frame.Bottom - point.Y) / monitor.Scale);

    private void Resize(int nextWidth, int nextHeight)
    {
        lock (gpu.Gate)
        {
            if (width != nextWidth || height != nextHeight)
            {
                target?.Dispose();
                target = null;
                swapChain.ResizeBuffers(2, (uint)nextWidth, (uint)nextHeight, Format.B8G8R8A8_UNorm,
                    SwapChainFlags.FrameLatencyWaitableObject).CheckError();
                width = nextWidth;
                height = nextHeight;
                var transform = Matrix3x2.CreateScale((float)frame.Width / width, (float)frame.Height / height);
                visual.SetTransform(transform).CheckError();
                gpu.Composition.Commit().CheckError();
            }
            target ??= gpu.CreateTarget(swapChain);
        }
    }

    private void Render()
    {
        try
        {
            using var clock = new FrameClock(changed);
            var batch = new SpriteBatch(scene.SpriteCapacity);
            var dipSize = new Vector2(frame.Width / monitor.Scale, frame.Height / monitor.Scale);
            double previous = 0, sample = 0, deadline = 0;
            int frames = 0;
            var raw = state.CursorLocation;
            var lastCursor = LocalCursor(new((int)raw.X, (int)raw.Y));
            Vector2 velocity = default;
            WorldSnapshot? previousWorld = null;
            while (!stopping)
            {
                if (suppressed || state.Read().Power.DisplaysAsleep)
                {
                    if (target is not null && (width != 1 || height != 1))
                    {
                        Resize(1, 1);
                        gpu.RenderSprites(target!, 1, 1, dipSize, []);
                        gpu.Present(swapChain);
                    }
                    previous = 0;
                    FramesPerSecond = 0;
                    changed.WaitOne();
                    continue;
                }

                double now = (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
                if (deadline > now)
                {
                    clock.Wait(deadline - now);
                    continue;
                }
                var world = state.Read();
                if (worldFor != null)
                    world = worldFor(world, previousWorld?.WindowsGeneration ?? -1, previousWorld);
                previousWorld = world;
                float dt = previous == 0 ? 1f / 60 : (float)Math.Clamp(now - previous, 0.001, 1.0 / 20);
                raw = state.CursorLocation;
                var cursor = LocalCursor(new((int)raw.X, (int)raw.Y));
                velocity = previous == 0 ? Vector2.Zero : Vector2.Lerp(velocity,
                    Vector2.Clamp((cursor - lastCursor) / dt, new(-4000), new(4000)), Math.Min(1, dt * 30));
                lastCursor = cursor;
                previous = now;
                batch.Reset();
                var activity = scene.Step(new(dt, now, world, cursor, velocity), batch);
                bool idle = activity.Kind == ActivityKind.Idle;
                waitingForInput = idle || activity.Kind == ActivityKind.Still;
                float scale = snow && world.Settings.HalfResolutionSnow
                    ? Math.Max(1, monitor.Scale / 2) / monitor.Scale : 1;
                Resize(idle ? 1 : Math.Max(1, (int)Math.Round(frame.Width * scale)),
                    idle ? 1 : Math.Max(1, (int)Math.Round(frame.Height * scale)));
                // DXGI owns the pacing handle until it is closed after the render thread stops.
                if (latencyHandle != 0 && Native.WaitForSingleObject(latencyHandle, 100) != 0)
                    continue;
                gpu.RenderSprites(target!, width, height, dipSize, batch.Sprites);
                gpu.Present(swapChain);
                finished = idle;

                frames++;
                if (sample == 0)
                    sample = now;
                if (now - sample >= 1)
                {
                    FramesPerSecond = frames / (now - sample);
                    frames = 0;
                    sample = now;
                }
                if (waitingForInput)
                {
                    FramesPerSecond = 0;
                    previous = 0;
                    sample = 0;
                    frames = 0;
                    changed.WaitOne();
                    continue;
                }

                float limit = world.Settings.FrameRate switch
                {
                    FrameRateLimit.Fps30 => 30, FrameRateLimit.Fps60 => 60, _ => monitor.RefreshRate
                };
                limit = Math.Min(Math.Min(limit, monitor.RefreshRate), EnvironmentFps);
                if (world.Power.Saving || world.ReduceMotion)
                    limit = Math.Min(limit, 30);
                if (activity.Fps > 0)
                    limit = Math.Min(limit, activity.Fps);
                deadline = now + 1 / limit;
            }
        }
        catch (Exception ex)
        {
            faulted = true;
            DebugLog.Write($"Overlay renderer stopped: {ex.GetType().Name}: {ex.Message}");
            failed(ex);
        }
    }

    public void Dispose()
    {
        stopping = true;
        changed.Set();
        renderThread.Join();
        lock (gpu.Gate)
        {
            target?.Dispose();
            compositionTarget.SetRoot(null);
            gpu.Composition.Commit();
            visual.Dispose();
            compositionTarget.Dispose();
            if (latencyHandle != 0)
                Native.CloseHandle(latencyHandle);
            swapChain.Dispose();
        }
        window.Dispose();
        changed.Dispose();
    }
}
