using System.Numerics;
using static System.MathF;

namespace Wintry.Core;

internal static class FireworkPalette
{
    public static readonly Vector3[] Colors = [
        new Vector3(1.0f, 0.3f, 0.32f), new Vector3(0.3f, 0.85f, 0.5f), new Vector3(1.0f, 0.78f, 0.3f),
        new Vector3(0.35f, 0.6f, 1.0f), new Vector3(0.85f, 0.4f, 1.0f), new Vector3(0.95f, 0.95f, 1.0f),
        new Vector3(1.0f, 0.55f, 0.2f),
    ];
    public static readonly Vector3 Gold = new(1.0f, 0.72f, 0.32f);
}

// Rockets rise from the bottom of the screen and burst into sparks. A show
// runs for `duration` seconds, ends with a short finale and goes idle once
// the last spark has faded.
public sealed class FireworksScene : IScene
{
    private enum Shell { Peony, Ring, Willow, Crackle, Palm }

    private record struct Rocket(Vector2 Position, Vector2 Velocity, float BurstAt, Shell Shell,
        Vector3 Color, float TrailCarry = 0);
    private record struct Spark(Vector2 Position, Vector2 Velocity, float Life, float MaxLife, float Size,
        Vector3 Color, float Drag, float Gravity, bool Flicker, bool Trails);

    private static readonly Shell[] Shells = Enum.GetValues<Shell>();

    private readonly Vector2 size;
    private readonly float duration;
    private readonly float intensity;
    private float elapsed;
    private float nextLaunch = 0.2f;
    private readonly List<Rocket> rockets = [];
    private readonly List<Spark> sparks = [];
    private Rng rng = new();

    public const int Capacity = 12_000;
    public int SpriteCapacity => Capacity;

    public FireworksScene(DipRect frame, float duration, float intensity)
    {
        size = frame.Size;
        this.duration = duration;
        this.intensity = intensity;
    }

    public bool WantsWake(Vector2 cursorGlobal) => false;

    public SceneActivity Step(FrameInput input, SpriteBatch batch)
    {
        var dt = input.Dt;
        elapsed += dt;
        var saving = input.World.Power.Saving;
        var finale = elapsed > duration - 4 && elapsed < duration;

        if (elapsed < duration)
        {
            nextLaunch -= dt;
            if (nextLaunch <= 0)
            {
                var volley = finale ? (int)(rng.Range(2, 4)) : (rng.Unit() < 0.2f ? 2 : 1);
                for (int k = 0; k < volley; k++) { Launch(); }
                float interval = finale ? 0.18f : 1.25f - 0.8f * intensity;
                nextLaunch = interval * rng.Range(0.6f, 1.4f) * (saving ? 1.8f : 1);
            }
        }

        UpdateRockets(dt);
        UpdateSparks(dt);
        Draw(batch);

        return IsFinished ? SceneActivity.Idle : SceneActivity.Animating;
    }

    public bool IsFinished => elapsed >= duration && rockets.Count == 0 && sparks.Count == 0;

    private void Launch()
    {
        var x = rng.Range(0.12f, 0.88f) * size.X;
        var apex = rng.Range(0.52f, 0.86f) * size.Y;
        // Speed that reaches the apex under Gravity: v = sqrt(2 g h).
        float g = 260;
        var vy = Sqrt(2 * g * apex);
        var color = FireworkPalette.Colors[rng.Index(FireworkPalette.Colors.Length)];
        rockets.Add(new Rocket(Position: new Vector2(x, -4), Velocity: new Vector2(rng.Signed() * 30, vy),
                              BurstAt: vy / g * rng.Range(0.92f, 1.0f),
                              Shell: Shells[rng.Index(Shells.Length)],
                              Color: color));
    }

    private void UpdateRockets(float dt)
    {
        var i = 0;
        while (i < rockets.Count)
        {
            var r = rockets[i];
            r.Velocity = r.Velocity with { Y = r.Velocity.Y - 260 * dt };
            r.Position += r.Velocity * dt;
            r.BurstAt -= dt;
            r.TrailCarry += dt * 70;
            while (r.TrailCarry >= 1)
            {
                r.TrailCarry -= 1;
                sparks.Add(new Spark(Position: r.Position + new Vector2(rng.Signed() * 1.5f, rng.Range(-4, 0)),
                                    Velocity: new Vector2(rng.Signed() * 12, rng.Range(-50, -10)),
                                    Life: rng.Range(0.3f, 0.6f), MaxLife: 0.6f, Size: rng.Range(1.6f, 2.6f),
                                    Color: FireworkPalette.Gold, Drag: 2, Gravity: 60,
                                    Flicker: true, Trails: false));
            }
            if (r.BurstAt <= 0)
            {
                Burst(r);
                rockets.RemoveUnordered(i);
                continue;
            }
            rockets[i] = r;
            i += 1;
        }
    }

    private void Burst(Rocket r)
    {
        // Each spark draws up to three sprites.
        var room = Capacity / 3 - sparks.Count;
        if (room <= 40)
            return;
        var scale = Min(size.X, size.Y) / 900;
        var speed = rng.Range(170, 260) * Max(0.7f, scale);
        switch (r.Shell)
        {
            case Shell.Peony:
            case Shell.Crackle:
                var count = Math.Min(room, (int)(rng.Range(130, 190)));
                var second = rng.Unit() < 0.35f
                    ? FireworkPalette.Colors[rng.Index(FireworkPalette.Colors.Length)] : r.Color;
                for (int k = 0; k < count; k++)
                {
                    // Uniform on a sphere, projected: looks round instead of a flat disc.
                    var z = rng.Signed();
                    var a = rng.Range(0, 2 * PI);
                    var rr = Sqrt(Max(0, 1 - z * z));
                    var dir = new Vector2(Cos(a) * rr, Sin(a) * rr);
                    sparks.Add(new Spark(Position: r.Position, Velocity: dir * speed * rng.Range(0.72f, 1.05f) + r.Velocity * 0.2f,
                                        Life: rng.Range(1.4f, 2.0f), MaxLife: 2.0f, Size: rng.Range(2.6f, 3.6f),
                                        Color: k % 2 == 0 ? r.Color : second, Drag: 1.6f, Gravity: 70,
                                        Flicker: r.Shell == Shell.Crackle, Trails: true));
                }
                break;
            case Shell.Ring:
                var ringCount = Math.Min(room, 70);
                var tilt = rng.Range(0, PI);
                var squash = rng.Range(0.35f, 1);
                for (int k = 0; k < ringCount; k++)
                {
                    var a = (float)k / ringCount * 2 * PI;
                    var dir = new Vector2(Cos(a), Sin(a) * squash);
                    dir = new Vector2(dir.X * Cos(tilt) - dir.Y * Sin(tilt), dir.X * Sin(tilt) + dir.Y * Cos(tilt));
                    sparks.Add(new Spark(Position: r.Position, Velocity: dir * speed, Life: rng.Range(1.3f, 1.7f), MaxLife: 1.7f,
                                        Size: 3.2f, Color: r.Color, Drag: 1.5f, Gravity: 55,
                                        Flicker: false, Trails: true));
                }
                break;
            case Shell.Willow:
                var willowCount = Math.Min(room, 110);
                for (int k = 0; k < willowCount; k++)
                {
                    var a = rng.Range(0, 2 * PI);
                    var s = speed * rng.Range(0.5f, 0.85f);
                    sparks.Add(new Spark(Position: r.Position, Velocity: new Vector2(Cos(a), Sin(a)) * s, Life: rng.Range(2.6f, 3.4f),
                                        MaxLife: 3.4f, Size: 2.6f, Color: FireworkPalette.Gold, Drag: 2.4f,
                                        Gravity: 45, Flicker: true, Trails: true));
                }
                break;
            case Shell.Palm:
                var arms = 7;
                for (int arm = 0; arm < arms; arm++)
                {
                    var a = (float)arm / (float)arms * 2 * PI + rng.Range(-0.15f, 0.15f);
                    for (int j = 0; j < 10; j++)
                    {
                        var s = speed * (0.6f + (float)j * 0.05f);
                        sparks.Add(new Spark(Position: r.Position, Velocity: new Vector2(Cos(a), Sin(a)) * s, Life: rng.Range(1.6f, 2.2f),
                                            MaxLife: 2.2f, Size: 3.4f - (float)j * 0.12f, Color: r.Color,
                                            Drag: 1.8f, Gravity: 80, Flicker: false, Trails: true));
                    }
                }
                break;
        }
        // A white flash, then the colour lights up the sky around the burst.
        sparks.Add(new Spark(Position: r.Position, Velocity: default, Life: 0.16f, MaxLife: 0.16f, Size: 140 * Max(0.7f, scale),
                            Color: new Vector3(1, 0.96f, 0.9f), Drag: 0, Gravity: 0, Flicker: false, Trails: false));
        var sky = r.Shell == Shell.Willow ? FireworkPalette.Gold : r.Color;
        sparks.Add(new Spark(Position: r.Position, Velocity: default, Life: 0.9f, MaxLife: 0.9f, Size: 520 * Max(0.7f, scale),
                            Color: sky, Drag: 0, Gravity: 0, Flicker: false, Trails: false));
    }

    private void UpdateSparks(float dt)
    {
        var i = 0;
        while (i < sparks.Count)
        {
            var s = sparks[i];
            s.Life -= dt;
            if (s.Life <= 0)
            {
                sparks.RemoveUnordered(i);
                continue;
            }
            s.Velocity *= Max(0, 1 - s.Drag * dt);
            s.Velocity = s.Velocity with { Y = s.Velocity.Y - s.Gravity * dt };
            s.Position += s.Velocity * dt;
            sparks[i] = s;
            i += 1;
        }
    }

    private void Draw(SpriteBatch batch)
    {
        foreach (var r in rockets)
        {
            batch.Add(new Sprite(kind: SpriteKind.Light, center: r.Position, size: new Vector2(22),
                             color: new Vector4(FireworkPalette.Gold, 1), parameters: new Vector4(1.4f, 0, 0, 0)));
        }
        foreach (var s in sparks)
        {
            var t = s.Life / s.MaxLife;
            var bright = Min(1, t * 1.6f);
            if (s.Flicker) { bright *= rng.Unit() < 0.35f ? 0.15f : 1; }
            if (s.Size > 40)
            {
                batch.Add(new Sprite(kind: SpriteKind.Light, center: s.Position, size: new Vector2(s.Size),
                                 color: new Vector4(s.Color, 1), parameters: new Vector4(t * t * (s.Size > 300 ? 0.22f : 0.6f), 0, 0, 0)));
                continue;
            }
            var speed = s.Velocity.Length();
            if (s.Trails && speed > 20)
            {
                // A streak stretched along the velocity reads as motion blur.
                var length = Min(60, 6 + speed * 0.12f);
                var angle = Atan2(s.Velocity.Y, s.Velocity.X);
                batch.Add(new Sprite(kind: SpriteKind.Light, center: s.Position - Vector2.Normalize(s.Velocity) * length * 0.35f,
                                 size: new Vector2(length, s.Size * 2.6f), color: new Vector4(s.Color, 1),
                                 rotation: angle, parameters: new Vector4(bright * 1.1f, 0, 0, 0)));
            }
            batch.Add(new Sprite(kind: SpriteKind.Light, center: s.Position, size: new Vector2(s.Size * 7),
                             color: new Vector4(s.Color, 1), parameters: new Vector4(bright * 0.7f, 0, 0, 0)));
            var hot = s.Color * 0.3f + new Vector3(0.7f);
            batch.Add(new Sprite(kind: SpriteKind.Light, center: s.Position, size: new Vector2(s.Size * 2.2f),
                             color: new Vector4(hot, 1), parameters: new Vector4(bright * 1.7f, 0, 0, 0)));
        }
    }
}
