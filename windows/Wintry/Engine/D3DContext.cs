using System.Numerics;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.Mathematics;
using Wintry.Core;

namespace Wintry.Engine;

internal sealed class D3DContext : IDisposable
{
    public const int MaxSprites = 20_000;
    internal object Gate { get; } = new();
    public ID3D11Device Device { get; }
    public IDCompositionDevice Composition { get; }
    private readonly IDXGIFactory2 factory;
    private readonly ID3D11DeviceContext context;
    private readonly ID3D11VertexShader vertex;
    private readonly ID3D11PixelShader pixel;
    private readonly ID3D11BlendState blend;
    private readonly ID3D11RasterizerState raster;
    private readonly ID3D11Buffer sprites, uniforms;
    private readonly ID3D11ShaderResourceView spriteView;

    public D3DContext()
    {
        FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0];
        var result = D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport,
            levels, out var device, out _, out var immediate);
        if (result.Failure)
            D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport,
                levels, out device, out _, out immediate).CheckError();
        Device = device!;
        context = immediate!;
        try
        {
            // The overlays render on their own threads and the settings previews on the UI thread;
            // Gate serialises our calls, this also covers DXGI and DirectComposition using the context.
            using (var multithread = context.QueryInterfaceOrNull<ID3D11Multithread>())
                multithread?.SetMultithreadProtected(true);
            using var dxgi = Device.QueryInterface<IDXGIDevice>();
            using var adapter = dxgi.GetAdapter();
            factory = adapter.GetParent<IDXGIFactory2>();
            Composition = DComp.DCompositionCreateDevice<IDCompositionDevice>(dxgi);

            vertex = Device.CreateVertexShader(Compiler.Compile(Shaders.HlslSource, "spriteVertex", "Wintry.hlsl", "vs_5_0").Span);
            pixel = Device.CreatePixelShader(Compiler.Compile(Shaders.HlslSource, "spriteFragment", "Wintry.hlsl", "ps_5_0").Span);
            blend = Device.CreateBlendState(new BlendDescription(Blend.One, Blend.InverseSourceAlpha, Blend.One, Blend.InverseSourceAlpha));
            raster = Device.CreateRasterizerState(RasterizerDescription.CullNone);
            sprites = Device.CreateBuffer(MaxSprites * 64, BindFlags.ShaderResource, ResourceUsage.Dynamic,
                CpuAccessFlags.Write, ResourceOptionFlags.BufferStructured, 64);
            spriteView = Device.CreateShaderResourceView(sprites);
            uniforms = Device.CreateBuffer(16, BindFlags.ConstantBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
        }
        catch
        {
            uniforms?.Dispose();
            spriteView?.Dispose();
            sprites?.Dispose();
            raster?.Dispose();
            blend?.Dispose();
            pixel?.Dispose();
            vertex?.Dispose();
            Composition?.Dispose();
            factory?.Dispose();
            context.Dispose();
            Device.Dispose();
            throw;
        }
    }

    public IDXGISwapChain2 CreateSwapChain(int width, int height, bool waitable, bool transparent = true)
    {
        lock (Gate)
        {
            using var chain = factory.CreateSwapChainForComposition(Device, new SwapChainDescription1
            {
                Width = (uint)width, Height = (uint)height,
                Format = Format.B8G8R8A8_UNorm, Stereo = false,
                SampleDescription = new(1, 0), BufferUsage = Usage.RenderTargetOutput,
                BufferCount = 2, Scaling = Scaling.Stretch, SwapEffect = SwapEffect.FlipSequential,
                AlphaMode = transparent ? AlphaMode.Premultiplied : AlphaMode.Ignore,
                Flags = waitable ? SwapChainFlags.FrameLatencyWaitableObject : SwapChainFlags.None
            });
            var swapChain = chain.QueryInterface<IDXGISwapChain2>();
            if (waitable)
                swapChain.MaximumFrameLatency = 1;
            return swapChain;
        }
    }

    /// <summary>Present touches the immediate context, so it must not overlap another thread's draw.</summary>
    public void Present(IDXGISwapChain1 chain)
    {
        lock (Gate)
            chain.Present(0, PresentFlags.None).CheckError();
    }

    public ID3D11RenderTargetView CreateTarget(IDXGISwapChain2 chain)
    {
        using var buffer = chain.GetBuffer<ID3D11Texture2D>(0);
        return Device.CreateRenderTargetView(buffer);
    }

    public unsafe void RenderSprites(ID3D11RenderTargetView target, int width, int height, Vector2 dipSize,
        ReadOnlySpan<Sprite> batch, Color4 background = default)
    {
        lock (Gate)
        {
            context.ClearRenderTargetView(target, background);
            if (batch.IsEmpty)
                return;
            if (batch.Length > MaxSprites)
                batch = batch[..MaxSprites];
            var mapped = context.Map(sprites, MapMode.WriteDiscard);
            batch.CopyTo(new Span<Sprite>((void*)mapped.DataPointer, batch.Length));
            context.Unmap(sprites, 0);

            mapped = context.Map(uniforms, MapMode.WriteDiscard);
            *(Vector4*)mapped.DataPointer = new(dipSize, 0, 0);
            context.Unmap(uniforms, 0);

            context.OMSetRenderTargets(target);
            context.OMSetBlendState(blend);
            context.RSSetState(raster);
            context.RSSetViewport(new Viewport(0, 0, width, height));
            context.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
            context.VSSetShader(vertex);
            context.VSSetConstantBuffer(0, uniforms);
            context.VSSetShaderResource(0, spriteView);
            context.PSSetShader(pixel);
            context.DrawInstanced(4, (uint)batch.Length, 0, 0);
            context.UnsetRenderTargets();
        }
    }

    public void Dispose()
    {
        context.ClearState();
        context.Flush();
        uniforms.Dispose();
        spriteView.Dispose();
        sprites.Dispose();
        raster.Dispose();
        blend.Dispose();
        pixel.Dispose();
        vertex.Dispose();
        Composition.Dispose();
        factory.Dispose();
        context.Dispose();
        Device.Dispose();
    }
}
