using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Wintry.Core;

public enum SpriteKind : uint
{
    SoftFlake, Crystal, PileColumn, RoundedRect, Bulb, Glow, Sparkle, Fairy, Globe, Light, Tube, Shadow, Edison
}

[StructLayout(LayoutKind.Sequential)]
public readonly struct Sprite(SpriteKind kind, Vector2 center, Vector2 size, Vector4 color,
    float rotation = 0, Vector4 parameters = default)
{
    public readonly Vector2 Center = center;
    public readonly Vector2 Size = size;
    public readonly Vector4 Color = color;
    public readonly Vector4 Parameters = parameters;
    public readonly float Rotation = rotation;
    public readonly SpriteKind Kind = kind;
    private readonly Vector2 padding = Vector2.Zero;
}

public sealed class SpriteBatch(int capacity)
{
    private readonly Sprite[] sprites = new Sprite[capacity];
    public int Count { get; private set; }
    public ReadOnlySpan<Sprite> Sprites => sprites.AsSpan(0, Count);

    public void Reset() => Count = 0;

    public void Add(Sprite sprite)
    {
        if (Count < sprites.Length)
            sprites[Count++] = sprite;
    }
}

internal struct Rng
{
    private ulong state;
    public Rng() : this(BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8))) => state = state == 0 ? 1 : state;
    public Rng(ulong seed) => state = seed;

    public ulong Next()
    {
        state ^= state << 13;
        state ^= state >> 7;
        state ^= state << 17;
        return state;
    }

    public float Unit() => (Next() >> 40) / (float)(1 << 24);
    public float Range(float lo, float hi) => lo + (hi - lo) * Unit();
    public float Signed() => Unit() * 2 - 1;
    public int Index(int count) => (int)(Next() % (ulong)count);
}
