using System.Numerics;
using static System.MathF;

namespace Wintry.Core;

public readonly record struct LightRail(Vector2 Start, Vector2 End, Vector2 Hang);

public sealed class LightsScene(DipRect frame, Func<WorldSnapshot, LightRail?> railFor,
    Func<WorldSnapshot, LightSettings> settingsFor) : IScene
{
    private struct Bulb
    {
        public float S, Rest, Angle, Velocity, Fade, Phase, Rate;
    }

    private readonly record struct Lit(Vector2 Center, Vector3 Rgb, float Brightness, float Alpha);
    private LightRail rail;
    private LightSettings settings = new();
    private Bulb[] bulbs = [];
    private Lit[] lit = [];
    private Vector2[] cable = [];
    private Rng rng = new();
    private int flicker = -1;
    private float flickerStart, nextFlicker;
    private Vector2 direction;
    private float length;

    public int SpriteCapacity => 20_000;
    public bool WantsWake(Vector2 cursor) => frame.Contains(cursor, 90);

    public SceneActivity Step(FrameInput input, SpriteBatch batch)
    {
        var next = settingsFor(input.World);
        if (!next.Enabled || input.World.Power.DisplaysAsleep || railFor(input.World) is not { } edge)
            return SceneActivity.Idle;
        float span = Vector2.Distance(edge.Start, edge.End);
        if (span < 1 || !float.IsFinite(span))
            return SceneActivity.Idle;

        bool rebuild = bulbs.Length == 0 || Vector2.Distance(edge.Start, rail.Start) > 0.5f ||
            Vector2.Distance(edge.End, rail.End) > 0.5f || edge.Hang != rail.Hang ||
            next.Spacing != settings.Spacing || next.SwagWidth != settings.SwagWidth ||
            next.SwagDepth != settings.SwagDepth;
        settings = next;
        if (rebuild)
            Rebuild(edge, span);

        float t = (float)(input.Time % 3600);
        bool moving = Simulate(input);
        var pattern = input.World.ReduceMotion ? LightPattern.Steady : settings.Pattern;
        UpdateFlicker(t, pattern != LightPattern.Steady);
        Draw(t, pattern, batch);

        if (moving || flicker >= 0)
            return SceneActivity.Animating;
        bool saving = input.World.Power.Saving;
        return pattern switch
        {
            LightPattern.Steady => SceneActivity.Still,
            LightPattern.Twinkle => SceneActivity.Ambient(saving ? 15 : 30),
            _ => SceneActivity.Ambient(saving ? 24 : 60)
        };
    }

    private Vector2 Point(float s)
    {
        float swag = 70 + settings.SwagWidth * 210;
        float width = length / Max(1, Round(length / swag, MidpointRounding.AwayFromZero));
        float u = s % width / width;
        return rail.Start + direction * s + rail.Hang * (4 * u * (1 - u) * (3 + settings.SwagDepth * 26));
    }

    private void Rebuild(LightRail edge, float span)
    {
        rail = edge;
        length = span;
        direction = (rail.End - rail.Start) / length;
        int count = Math.Max(2, (int)(length / (18 + settings.Spacing * 32)));
        bulbs = new Bulb[count];
        lit = new Lit[count];
        for (int i = 0; i < count; i++)
        {
            var random = new Rng(unchecked((ulong)i * 0x9E37_79B9_7F4A_7C15 + 0x1234_5678));
            random.Next();
            float rest = random.Signed() * 0.32f;
            bulbs[i] = new Bulb
            {
                S = length / count * (i + 0.5f),
                Rest = rest,
                Angle = rest,
                Fade = 1,
                Phase = random.Range(0, 2 * PI),
                Rate = random.Range(0.7f, 2.2f)
            };
        }
        cable = new Vector2[(int)(length / 5) + 2];
        for (int i = 0; i < cable.Length - 1; i++)
            cable[i] = Point(i * 5);
        cable[^1] = Point(length);
    }

    private static Vector2 Rotate(Vector2 v, float angle)
    {
        (float s, float c) = SinCos(angle);
        return new(v.X * c - v.Y * s, v.X * s + v.Y * c);
    }

    private Vector2 BulbSize
    {
        get
        {
            float w = 6.5f + settings.BulbSize * 9;
            return settings.Style switch
            {
                LightStyle.Small => new(w * 0.72f, w * 1.25f),
                LightStyle.Edison => new(w, w * 1.45f),
                LightStyle.Fairy => new(w * 0.55f),
                LightStyle.Globe => new(w * 1.05f),
                _ => new(w, w * 1.55f)
            };
        }
    }

    private bool Simulate(FrameInput input)
    {
        bool moving = false;
        float dt = input.Dt;
        float bulbLength = BulbSize.Y;
        foreach (ref var b in bulbs.AsSpan())
        {
            var center = Point(b.S) + Rotate(rail.Hang, b.Angle) * (bulbLength * 0.75f);
            var delta = center - input.Cursor;
            float distance = delta.Length();
            switch (input.World.ReduceMotion ? MouseReaction.None : settings.MouseReaction)
            {
                case MouseReaction.Swing:
                    float push = 0;
                    if (distance < 70)
                    {
                        float falloff = 1 - distance / 70;
                        float side = Vector2.Dot(delta, direction) >= 0 ? 1 : -1;
                        push = side * falloff * falloff * 70 + Vector2.Dot(input.CursorVelocity, direction) * falloff * 0.06f;
                    }
                    b.Velocity += (-38 * (b.Angle - b.Rest) - 3.2f * b.Velocity + push) * dt;
                    b.Angle = Math.Clamp(b.Angle + b.Velocity * dt, -1.2f, 1.2f);
                    moving |= Abs(b.Angle - b.Rest) > 0.002f || Abs(b.Velocity) > 0.01f || push != 0;
                    b.Fade = 1;
                    break;
                case MouseReaction.Fade:
                    float target = Math.Clamp((distance - 30) / 90, 0, 1);
                    b.Fade += (target - b.Fade) * Min(1, dt * 10);
                    moving |= Abs(target - b.Fade) > 0.005f;
                    b.Angle = b.Rest;
                    break;
                default:
                    b.Angle = b.Rest;
                    b.Fade = 1;
                    break;
            }
        }
        return moving;
    }

    private void UpdateFlicker(float time, bool enabled)
    {
        if (!enabled)
        {
            flicker = -1;
            return;
        }
        if (time - flickerStart > 0.7f || time < flickerStart)
            flicker = -1;
        if (nextFlicker == 0 || nextFlicker - time > 60)
            nextFlicker = time + rng.Range(12, 40);
        if (flicker < 0 && time >= nextFlicker)
        {
            flicker = rng.Index(bulbs.Length);
            flickerStart = time;
            nextFlicker = time + rng.Range(15, 45);
        }
    }

    private float Brightness(LightPattern pattern, float t, int index, Bulb b)
    {
        float speed = 0.3f + settings.PatternSpeed * 1.4f;
        float phase = (t * speed * 1.1f - index / 7f) % 1;
        float wave = Sin(t * b.Rate * speed + b.Phase) * 0.5f + 0.5f;
        float dip = Pow(Sin(t * b.Rate * 0.37f * speed + b.Phase * 1.7f) * 0.5f + 0.5f, 12);
        float brightness = pattern switch
        {
            LightPattern.Twinkle => 0.55f + 0.45f * wave - 0.45f * dip,
            LightPattern.Wave => 0.25f + 0.75f * (Sin(t * 2.4f * speed - index * 0.5f) * 0.5f + 0.5f),
            LightPattern.Chase => 0.15f + 0.85f * Pow(1 - (phase < 0 ? phase + 1 : phase), 4),
            LightPattern.Alternate => 0.2f + 0.8f * (Cos(PI * (t * speed + index % 2)) * 0.5f + 0.5f),
            _ => 1
        };
        if (index == flicker)
        {
            float noise = Sin((int)((t - flickerStart) * 22) * 12.9898f + index * 78.233f) * 43758.547f;
            if (noise - Floor(noise) < 0.55f)
                brightness *= 0.12f;
        }
        return brightness;
    }

    private void Draw(float t, LightPattern pattern, SpriteBatch batch)
    {
        float opacity = settings.Opacity;
        float thickness = 0.8f + settings.CableThickness * 1.8f;
        Vector3 cableRgb = settings.CableColor switch
        {
            CableColor.Black => new(0.06f, 0.06f, 0.07f),
            CableColor.White => new(0.90f, 0.91f, 0.92f),
            CableColor.Copper => new(0.70f, 0.43f, 0.24f),
            _ => new(0.10f, 0.25f, 0.14f)
        };
        var palette = Colors(settings.Palette);
        var size = BulbSize;
        float baseRotation = Atan2(rail.Hang.Y, rail.Hang.X) + PI / 2;
        Vector2 normal = new(-direction.Y, direction.X);
        Vector2 shadowOffset = new(0.8f, -1.6f);

        for (int i = 0; i < bulbs.Length; i++)
        {
            var b = bulbs[i];
            var dir = Rotate(rail.Hang, b.Angle);
            float neck = size.X * (settings.Style == LightStyle.Fairy ? 0.2f : 0.55f);
            var center = Point(b.S) + dir * (neck + size.Y * 0.45f);
            lit[i] = new(center, palette[i % palette.Length], Brightness(pattern, t, i, b), opacity * b.Fade);
            batch.Add(new(SpriteKind.Shadow, center + shadowOffset, size * new Vector2(1.9f, 1.5f),
                new(0, 0, 0, lit[i].Alpha), parameters: new(0.32f, 0, 0, 0)));
        }

        foreach (var bulb in lit)
        {
            if (bulb.Brightness <= 0.05f)
                continue;
            float spill = bulb.Brightness * bulb.Brightness;
            batch.Add(new(SpriteKind.Light, bulb.Center, new(size.Y * 5.5f), new(bulb.Rgb, bulb.Alpha),
                parameters: new(spill * 0.2f, 0, 0, 0)));
            batch.Add(new(SpriteKind.Light, bulb.Center, new(size.Y * 2.4f), new(bulb.Rgb, bulb.Alpha),
                parameters: new(spill * 0.42f, 0, 0, 0)));
        }

        for (int strand = 0; strand < 2; strand++)
        {
            Vector2 previous = default;
            for (int j = 0; j < cable.Length; j++)
            {
                float phase = strand == 0 ? 0 : PI;
                var p = cable[j] + normal * (Sin(j * 5 * 0.55f + phase) * thickness * 0.45f);
                if (j > 0)
                {
                    var delta = p - previous;
                    var center = (previous + p) * 0.5f;
                    float rotation = Atan2(delta.Y, delta.X);
                    Vector2 segment = new(delta.Length() + thickness * 0.6f, thickness * 0.8f);
                    Vector4 rounding = new(thickness * 0.4f, 0, 0, 0);
                    if (strand == 0)
                        batch.Add(new(SpriteKind.RoundedRect, center + shadowOffset * 0.6f, segment,
                            new(0, 0, 0, opacity * 0.22f), rotation, rounding));
                    batch.Add(new(SpriteKind.Tube, center, segment,
                        new(cableRgb * (strand == 0 ? 1 : 0.78f), opacity), rotation, rounding));
                }
                previous = p;
            }
        }

        var kind = settings.Style switch
        {
            LightStyle.Edison => SpriteKind.Edison,
            LightStyle.Fairy => SpriteKind.Fairy,
            LightStyle.Globe => SpriteKind.Globe,
            _ => SpriteKind.Bulb
        };
        for (int i = 0; i < bulbs.Length; i++)
        {
            var b = bulbs[i];
            var l = lit[i];
            float rotation = baseRotation + b.Angle;
            if (kind != SpriteKind.Fairy)
            {
                float socket = size.X * 0.6f;
                batch.Add(new(SpriteKind.Tube, Point(b.S) + Rotate(rail.Hang, b.Angle) * (socket * 0.5f),
                    new(socket, size.X * 0.58f), new(cableRgb * 1.15f + new Vector3(0.03f), l.Alpha),
                    rotation + PI / 2, new(1.4f, 4, 0, 0)));
            }
            batch.Add(new(kind, l.Center, size, new(l.Rgb, l.Alpha), rotation,
                new(l.Brightness, settings.Style == LightStyle.Small ? 1 : 0, 0, 0)));
        }

        foreach (var l in lit)
            if (l.Brightness > 0.05f)
                batch.Add(new(SpriteKind.Glow, l.Center, new(size.Y * 2.6f), new(l.Rgb, l.Alpha),
                    parameters: new(l.Brightness * l.Brightness * 0.5f, 0, 0, 0)));
    }

    private static readonly Vector3[][] Palettes =
    [
        [new(1, .18f, .16f), new(.16f, .85f, .32f), new(1, .72f, .12f), new(.20f, .45f, 1), new(1, .36f, .72f)],
        [new(1, .82f, .55f)],
        [new(.86f, .93f, 1)],
        [new(1, .16f, .18f), new(1, .95f, .92f)],
        [new(.18f, .80f, .36f), new(1, .76f, .24f), new(.95f, .20f, .18f)],
        [new(1, .2f, .2f), new(1, .6f, .1f), new(1, .92f, .2f), new(.2f, .9f, .35f), new(.2f, .55f, 1), new(.62f, .3f, 1)]
    ];

    public static ReadOnlySpan<Vector3> Colors(LightPalette palette) => Palettes[(int)palette];
}
