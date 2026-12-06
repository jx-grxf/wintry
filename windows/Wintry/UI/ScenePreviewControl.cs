using System.Diagnostics;
using Feature = Wintry.Engine.Feature;
using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Wintry.Core;
using Wintry.Engine;
using Color = Windows.UI.Color;

namespace Wintry.UI;

internal sealed class ScenePreviewControl : Grid
{
    private static readonly Guid PanelNativeId = new("63aad0b8-7c24-40ff-85a8-640d944cc325");
    private readonly D3DContext? gpu;
    private readonly Feature feature;
    private readonly Func<WintrySettings> settings;
    private readonly SwapChainPanel panel = new();
    private readonly DispatcherQueueTimer timer;
    private readonly TextBlock unavailable = new()
    {
        Text = "Live preview unavailable",
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Foreground = new SolidColorBrush(Color.FromArgb(255, 215, 225, 238))
    };
    private IDXGISwapChain2? chain;
    private ID3D11RenderTargetView? target;
    private IScene? scene;
    private SpriteBatch? batch;
    private Vector2 cursor = new(-10_000), lastCursor = new(-10_000);
    private float time;
    private long tick;
    private bool failed;
    private readonly Windows.UI.ViewManagement.UISettings accessibility = new();
    private bool reduceMotion;

    public ScenePreviewControl(D3DContext? gpu, Feature feature, Func<WintrySettings> settings, double height = 166,
        float cornerRadius = 8)
    {
        this.gpu = gpu;
        this.feature = feature;
        this.settings = settings;
        Height = height;
        Background = new SolidColorBrush(Color.FromArgb(255, 14, 23, 37));
        Children.Add(panel);
        Children.Add(unavailable);
        unavailable.Visibility = Visibility.Collapsed;
        timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(1000d / 30);
        timer.Tick += (_, _) => Render();
        Loaded += (_, _) => Recreate();
        Unloaded += (_, _) => Release();
        SizeChanged += (_, e) =>
        {
            Round(e.NewSize, cornerRadius);
            Recreate();
        };
        panel.CompositionScaleChanged += (_, _) => Recreate();
        PointerMoved += OnPointer;
        PointerExited += (_, _) => cursor = new(-10_000);
    }

    /// <summary>
    /// Border.CornerRadius doesn't clip a swap chain, so round the composition visual itself.
    /// </summary>
    private void Round(global::Windows.Foundation.Size size, float radius)
    {
        if (radius <= 0 || size.Width < 1 || size.Height < 1)
            return;
        var visual = ElementCompositionPreview.GetElementVisual(this);
        var compositor = visual.Compositor;
        var shape = compositor.CreateRoundedRectangleGeometry();
        shape.Size = new((float)size.Width, (float)size.Height);
        shape.CornerRadius = new(radius, radius);
        visual.Clip = compositor.CreateGeometricClip(shape);
    }

    private void OnPointer(object sender, PointerRoutedEventArgs args)
    {
        var p = args.GetCurrentPoint(this).Position;
        cursor = new((float)p.X, (float)(ActualHeight - p.Y));
    }

    private void Recreate()
    {
        if (failed || !IsLoaded || ActualWidth < 2 || ActualHeight < 2)
            return;
        Release();
        if (gpu is null)
        {
            unavailable.Visibility = Visibility.Visible;
            return;
        }

        reduceMotion = !accessibility.AnimationsEnabled;
        if (reduceMotion && feature is Feature.Fireworks or Feature.Pointer)
        {
            unavailable.Text = "Preview paused by Windows animation settings";
            unavailable.Visibility = Visibility.Visible;
            return;
        }
        unavailable.Visibility = Visibility.Collapsed;

        try
        {
            float sx = Math.Max(1, panel.CompositionScaleX), sy = Math.Max(1, panel.CompositionScaleY);
            int width = (int)Math.Ceiling(ActualWidth * sx), height = (int)Math.Ceiling(ActualHeight * sy);
            chain = gpu.CreateSwapChain(width, height, false, false);
            chain.MatrixTransform = Matrix3x2.CreateScale(1 / sx, 1 / sy);
            SetSwapChain(chain.NativePointer);
            target = gpu.CreateTarget(chain);
            var frame = new DipRect(0, 0, (float)ActualWidth, (float)ActualHeight);
            scene = feature switch
            {
                Feature.Snow => new SnowScene(frame, allowsWindowPiles: false),
                Feature.TopLights or Feature.TaskbarLights => new LightsScene(frame,
                    _ => new(new(0, frame.Height * 0.64f), new(frame.Width, frame.Height * 0.64f), new(0, -1)),
                    w => feature == Feature.TopLights ? w.Settings.TopLights : w.Settings.TaskbarLights),
                Feature.Fireworks => new FireworksScene(frame, 7, settings().NewYear.Intensity),
                _ => new PointerScene(frame)
            };
            batch = new(scene.SpriteCapacity);
            time = 0;
            tick = Stopwatch.GetTimestamp();
            Render();
            if (!reduceMotion)
                timer.Start();
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void Render()
    {
        if (gpu is null || scene is null || batch is null || chain is null || target is null)
            return;
        try
        {
            var now = Stopwatch.GetTimestamp();
            float dt = (float)Math.Clamp(Stopwatch.GetElapsedTime(tick, now).TotalSeconds, 0.001, 0.05);
            time += dt;
            tick = now;
            var config = settings();
            var snapshot = new WorldSnapshot
            {
                ReduceMotion = reduceMotion,
                Settings = config with
                {
                    Snow = config.Snow with { Enabled = true },
                    TopLights = config.TopLights with { Enabled = true },
                    TaskbarLights = config.TaskbarLights with { Enabled = true },
                    Pointer = config.Pointer with { Enabled = true }
                }
            };
            var p = cursor;
            if (feature == Feature.Pointer && p.X < -1000)
                p = new((float)ActualWidth * (0.5f + 0.32f * MathF.Sin(time * 1.7f)),
                    (float)ActualHeight * (0.5f + 0.26f * MathF.Sin(time * 2.4f)));
            var velocity = Vector2.Clamp((p - lastCursor) / dt, new(-2000), new(2000));
            lastCursor = p;
            batch.Reset();
            var activity = scene.Step(new(dt, time, snapshot, p, velocity), batch);
            var size = chain.Description1;
            gpu.RenderSprites(target, (int)size.Width, (int)size.Height, new((float)ActualWidth, (float)ActualHeight),
                batch.Sprites, new Color4(0.055f, 0.09f, 0.145f, 1));
            gpu.Present(chain);
            if (feature == Feature.Fireworks && activity == SceneActivity.Idle)
                scene = new FireworksScene(new(0, 0, (float)ActualWidth, (float)ActualHeight), 7, config.NewYear.Intensity);
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void Fail(Exception ex)
    {
        Trace.TraceError(ex.ToString());
        failed = true;
        panel.Visibility = Visibility.Collapsed;
        unavailable.Visibility = Visibility.Visible;
        Release();
    }

    private void Release()
    {
        timer.Stop();
        target?.Dispose();
        target = null;
        if (chain is { } oldChain)
        {
            try { SetSwapChain(0); }
            catch (COMException ex) { Trace.TraceError(ex.ToString()); }
            oldChain.Dispose();
            chain = null;
        }
    }

    private unsafe void SetSwapChain(nint swapChain)
    {
        nint inspectable = WinRT.MarshalInspectable<SwapChainPanel>.FromManaged(panel);
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(inspectable, in PanelNativeId, out nint native));
            try
            {
                var set = (delegate* unmanaged[Stdcall]<nint, nint, int>)(*(nint**)native)[3];
                Marshal.ThrowExceptionForHR(set(native, swapChain));
            }
            finally { Marshal.Release(native); }
        }
        finally { Marshal.Release(inspectable); }
    }
}
