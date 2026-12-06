using System.Numerics;
using static System.MathF;

namespace Wintry.Core;

// Particles that follow the pointer. Only runs while the pointer moves or
// particles are still alive.
public sealed class PointerScene : IScene
{
    private record struct Mote(Vector2 Position, Vector2 Velocity, float Size, float Life, float MaxLife,
        float Rotation, float Spin, Vector3 Color);

    private static readonly Vector3[] ConfettiColors =
    [
        new(1, 0.25f, 0.3f), new(0.2f, 0.8f, 0.45f), new(1, 0.8f, 0.2f),
        new(0.3f, 0.55f, 1), new(0.85f, 0.35f, 1)
    ];

    private readonly DipRect globalFrame;
    private readonly List<Mote> motes = [];
    private Rng rng = new();
    private Vector2? lastCursor;
    private float carry;

    public const int Capacity = 6_000;
    public int SpriteCapacity => Capacity;

    public PointerScene(DipRect globalFrame)
    {
        this.globalFrame = globalFrame;
    }

    public bool WantsWake(Vector2 cursorGlobal) => globalFrame.Contains(cursorGlobal, 4);

    public SceneActivity Step(FrameInput input, SpriteBatch batch)
    {
        var settings = input.World.Settings.Pointer;
        var size = globalFrame.Size;
        var cursor = input.Cursor;
        var inside = cursor.X >= 0 && cursor.Y >= 0 && cursor.X <= size.X && cursor.Y <= size.Y;

        if (settings.Enabled && inside && lastCursor is { } last)
        {
            var travel = Vector2.Distance(cursor, last);
            if (travel > 0.5f && travel < 600)
            {
                float density = input.World.Power.Saving ? 0.05f : 0.11f;
                carry += travel * density * (0.3f + settings.Intensity * 1.4f);
                while (carry >= 1)
                {
                    carry -= 1;
                    var along = last + (cursor - last) * rng.Unit();
                    Emit(settings.Effect, along, velocity: input.CursorVelocity);
                }
            }
        }
        lastCursor = inside ? cursor : null;

        Update(input.Dt, settings.Effect);
        Draw(settings.Effect, batch);
        return motes.Count == 0 && !(inside && input.CursorVelocity.Length() > 5) ? SceneActivity.Idle : SceneActivity.Animating;
    }

    private void Emit(PointerEffect effect, Vector2 p, Vector2 velocity)
    {
        if (motes.Count >= Capacity)
            return;
        var back = -velocity * 0.08f;
        switch (effect)
        {
            case PointerEffect.Snowfall:
                motes.Add(new Mote(Position: p + new Vector2(rng.Signed() * 6, rng.Signed() * 6),
                                  Velocity: back * 0.5f + new Vector2(rng.Signed() * 18, rng.Range(-30, -8)),
                                  Size: rng.Range(3, 7.5f), Life: 1.8f, MaxLife: 1.8f,
                                  Rotation: rng.Range(0, 6.3f), Spin: rng.Signed() * 2, Color: new Vector3(0.95f, 0.98f, 1)));
                break;
            case PointerEffect.Sparkles:
                var gold = rng.Unit() < 0.6f;
                motes.Add(new Mote(Position: p + new Vector2(rng.Signed() * 9, rng.Signed() * 9),
                                  Velocity: back * 0.3f + new Vector2(rng.Signed() * 25, rng.Signed() * 25),
                                  Size: rng.Range(5, 12), Life: rng.Range(0.5f, 1.0f), MaxLife: 1.0f,
                                  Rotation: rng.Range(0, 0.8f), Spin: rng.Signed() * 1.5f,
                                  Color: gold ? new Vector3(1, 0.85f, 0.45f) : new Vector3(0.9f, 0.95f, 1)));
                break;
            case PointerEffect.Confetti:
                motes.Add(new Mote(Position: p, Velocity: back + new Vector2(rng.Signed() * 140, rng.Range(60, 220)),
                                  Size: rng.Range(4, 7), Life: 2.2f, MaxLife: 2.2f,
                                  Rotation: rng.Range(0, 6.3f), Spin: rng.Signed() * 9,
                                  Color: ConfettiColors[rng.Index(ConfettiColors.Length)]));
                break;
            case PointerEffect.Comet:
                motes.Add(new Mote(Position: p, Velocity: back * 0.2f, Size: rng.Range(16, 26), Life: 0.45f, MaxLife: 0.45f,
                                  Rotation: 0, Spin: 0, Color: new Vector3(0.55f, 0.8f, 1)));
                break;
            case PointerEffect.Fireworks:
                // Mostly a gold fuse trail, now and then a small burst.
                if (rng.Unit() < 0.08f)
                {
                    var color = FireworkPalette.Colors[rng.Index(FireworkPalette.Colors.Length)];
                    for (int k = 0; k < 18 && motes.Count < Capacity; k++)
                    {
                        var a = (float)k / 18 * 2 * PI + rng.Range(-0.1f, 0.1f);
                        motes.Add(new Mote(Position: p, Velocity: new Vector2(Cos(a), Sin(a)) * rng.Range(70, 110),
                                          Size: rng.Range(2.4f, 3.2f), Life: rng.Range(0.7f, 1.0f), MaxLife: 1.0f,
                                          Rotation: 0, Spin: 0, Color: color));
                    }
                }
                else
                {
                    motes.Add(new Mote(Position: p + new Vector2(rng.Signed() * 3, rng.Signed() * 3),
                                      Velocity: back * 0.2f + new Vector2(rng.Signed() * 20, rng.Range(-40, 0)),
                                      Size: rng.Range(1.6f, 2.4f), Life: rng.Range(0.3f, 0.55f), MaxLife: 0.55f,
                                      Rotation: 0, Spin: 0, Color: FireworkPalette.Gold));
                }
                break;
        }
    }

    private void Update(float dt, PointerEffect effect)
    {
        var i = 0;
        while (i < motes.Count)
        {
            var m = motes[i];
            m.Life -= dt;
            if (m.Life <= 0)
            {
                motes.RemoveUnordered(i);
                continue;
            }
            switch (effect)
            {
                case PointerEffect.Snowfall:
                    m.Velocity = m.Velocity with { Y = m.Velocity.Y + (-26 - m.Velocity.Y) * Min(1, dt * 2) };
                    m.Velocity = m.Velocity with { X = m.Velocity.X * 1 - dt };
                    break;
                case PointerEffect.Sparkles:
                    m.Velocity *= 1 - 2 * dt;
                    break;
                case PointerEffect.Confetti:
                    m.Velocity = m.Velocity with { Y = m.Velocity.Y - 420 * dt };
                    m.Velocity *= 1 - 1.6f * dt;
                    break;
                case PointerEffect.Comet:
                    m.Velocity *= 1 - 4 * dt;
                    break;
                case PointerEffect.Fireworks:
                    m.Velocity *= Max(0, 1 - 2.2f * dt);
                    m.Velocity = m.Velocity with { Y = m.Velocity.Y - 70 * dt };
                    break;
            }
            m.Position += m.Velocity * dt;
            m.Rotation += m.Spin * dt;
            motes[i] = m;
            i += 1;
        }
    }

    private void Draw(PointerEffect effect, SpriteBatch batch)
    {
        foreach (var m in motes)
        {
            var t = m.Life / m.MaxLife;
            switch (effect)
            {
                case PointerEffect.Snowfall:
                    batch.Add(new Sprite(kind: SpriteKind.Crystal, center: m.Position, size: new Vector2(m.Size),
                                     color: new Vector4(m.Color, Min(1, t * 2) * 0.9f), rotation: m.Rotation));
                    break;
                case PointerEffect.Sparkles:
                    var twinkle = 0.6f + 0.4f * Sin(m.Life * 22);
                    batch.Add(new Sprite(kind: SpriteKind.Sparkle, center: m.Position, size: new Vector2(m.Size * (0.4f + 0.6f * t)),
                                     color: new Vector4(m.Color, t * twinkle), rotation: m.Rotation));
                    break;
                case PointerEffect.Confetti:
                    var flip = Abs(Cos(m.Rotation * 0.7f));
                    batch.Add(new Sprite(kind: SpriteKind.RoundedRect, center: m.Position, size: new Vector2(m.Size, m.Size * 0.55f * (0.2f + 0.8f * flip)),
                                     color: new Vector4(m.Color * (0.75f + 0.25f * flip), Min(1, t * 3)), rotation: m.Rotation,
                                     parameters: new Vector4(0.8f, 0, 0, 0)));
                    break;
                case PointerEffect.Comet:
                    batch.Add(new Sprite(kind: SpriteKind.Light, center: m.Position, size: new Vector2(m.Size * (0.3f + 0.7f * t)),
                                     color: new Vector4(m.Color, 1), parameters: new Vector4(t * 0.9f, 0, 0, 0)));
                    break;
                case PointerEffect.Fireworks:
                    var bright = Min(1, t * 1.6f) * (rng.Unit() < 0.2f ? 0.3f : 1);
                    batch.Add(new Sprite(kind: SpriteKind.Light, center: m.Position, size: new Vector2(m.Size * 5),
                                     color: new Vector4(m.Color, 1), parameters: new Vector4(bright * 0.55f, 0, 0, 0)));
                    batch.Add(new Sprite(kind: SpriteKind.Light, center: m.Position, size: new Vector2(m.Size * 1.8f),
                                     color: new Vector4(m.Color * 0.35f + new Vector3(0.65f), 1),
                                     parameters: new Vector4(bright * 1.3f, 0, 0, 0)));
                    break;
            }
        }
    }
}
