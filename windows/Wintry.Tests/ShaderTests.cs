using System.Runtime.InteropServices;
using Vortice.D3DCompiler;

namespace Wintry.Tests;

public sealed class ShaderTests
{
    [Fact]
    public void SpriteStrideAndOffsetsMatchShader()
    {
        Assert.Equal(64, Marshal.SizeOf<Sprite>());
        Assert.Equal(16, Marshal.OffsetOf<Sprite>(nameof(Sprite.Color)).ToInt32());
        Assert.Equal(32, Marshal.OffsetOf<Sprite>(nameof(Sprite.Parameters)).ToInt32());
        Assert.Equal(48, Marshal.OffsetOf<Sprite>(nameof(Sprite.Rotation)).ToInt32());
        Assert.Equal(52, Marshal.OffsetOf<Sprite>(nameof(Sprite.Kind)).ToInt32());
        Assert.Equal(Enumerable.Range(0, 13), Enum.GetValues<SpriteKind>().Select(kind => (int)kind));
    }

    [WindowsFact]
    public void BothStagesCompileWithD3DCompiler()
    {
        Assert.False(Compiler.Compile(Shaders.HlslSource, "spriteVertex", "Wintry.hlsl", "vs_5_0").IsEmpty);
        Assert.False(Compiler.Compile(Shaders.HlslSource, "spriteFragment", "Wintry.hlsl", "ps_5_0").IsEmpty);
    }

    private sealed class WindowsFactAttribute : FactAttribute
    {
        public WindowsFactAttribute()
        {
            if (!OperatingSystem.IsWindows())
                Skip = "The Direct3D compiler is provided by Windows.";
        }
    }
}
