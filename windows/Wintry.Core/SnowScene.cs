using System.Numerics;
using static System.MathF;

namespace Wintry.Core;

public sealed class SnowScene : IScene
{
    private enum FlakeKind { Soft, Crystal, Bokeh }
    private struct Flake
    {
        public Vector2 Position, Velocity;
        public float Size, Depth, Speed, Phase, SwayRate, Rotation, Spin;
        public FlakeKind Kind;
    }

    private struct Particle
    {
        public Vector2 Position, Velocity;
        public float Size, Life, MaxLife;
        public bool Puff;
    }

    private sealed record Pile(Heightfield Field, float Width, EdgeRange[] Visible)
    {
        public bool IsVisible(float x)
        {
            foreach (var range in Visible)
                if (range.Contains(x))
                    return true;
            return false;
        }
    }

    private readonly DipRect bounds;
    private readonly bool allowsWindowPiles;
    private readonly float highestSurface;
    private readonly float[] cap;
    private readonly List<(float X, float Length, float Width)> icicles = [];
    private readonly List<Flake> flakes = [];
    private readonly List<Particle> particles = [];
    private readonly Dictionary<nint, Pile> piles = [];
    private readonly List<double> shakeTimes = [];
    private Rng rng = new();
    private Heightfield? bottom;
    private SnowSettings settings = new();
    private int generation = -1, frame;
    private int desiredCount;
    private bool filled;
    private double lastWindowSync, flurryUntil;
    private float lastShakeSign, gustX = -10_000, gustDirection = 1, gustStrength;
    private float capOpacity;

    public SnowScene(DipRect bounds, float topInset = 0, bool allowsWindowPiles = true)
    {
        this.bounds = bounds;
        this.allowsWindowPiles = allowsWindowPiles;
        highestSurface = bounds.Height - topInset - 2;
        cap = new float[(int)(bounds.Width / Heightfield.BinWidth) + 1];
        float p1 = rng.Range(0, 6.3f), p2 = rng.Range(0, 6.3f), p3 = rng.Range(0, 6.3f);
        for (int i = 0; i < cap.Length; i++)
        {
            float x = i * Heightfield.BinWidth;
            float wave = Sin(x * 0.011f + p1) * 1.2f + Sin(x * 0.047f + p2) * 0.8f + Sin(x * 0.13f + p3) * 0.45f;
            cap[i] = Max(0.8f, 3.2f + wave);
        }
        for (float x = rng.Range(20, 120); x < bounds.Width - 10; x += rng.Range(60, 260))
            icicles.Add((x, rng.Range(3, 11), rng.Range(1.6f, 2.8f)));
    }

    public int SpriteCapacity => 20_000;
    public bool WantsWake(Vector2 cursor) => false;

    public SceneActivity Step(FrameInput input, SpriteBatch batch)
    {
        var next = input.World.Settings.Snow;
        bool pileSettingChanged = next.SettleOnWindows != settings.SettleOnWindows ||
            next.Enabled != settings.Enabled || next.FlakeSize != settings.FlakeSize;
        settings = next;
        bool enabled = settings.Enabled && !input.World.Power.DisplaysAsleep;
        bool flurry = input.Time < flurryUntil;
        float dt = input.Dt;
        float amount = Math.Clamp(settings.Amount, 0, 1);
        desiredCount = enabled
            ? Math.Min(4500, (int)((20 + Pow(amount, 1.7f) * 800) * (bounds.Width * bounds.Height / 1_000_000) *
                (input.World.Power.Saving ? 0.5f : 1) * (flurry ? 1.8f : 1)))
            : 0;
        int add = filled ? Math.Min(desiredCount - flakes.Count, 40) : desiredCount;
        for (int i = 0; i < add; i++)
            flakes.Add(MakeFlake(!filled));
        filled |= add > 0;
        if (enabled && !input.World.ReduceMotion && bounds.Contains(input.Cursor))
            DetectShake(input);

        if (enabled && (generation != input.World.WindowsGeneration || pileSettingChanged))
        {
            SyncPiles(input.World, (float)Max((float)(input.Time - lastWindowSync), 1f / 60));
            generation = input.World.WindowsGeneration;
            lastWindowSync = input.Time;
        }

        if (enabled && settings.SettleAtBottom)
        {
            bottom ??= new(0, bounds.Width, 0, 9 + amount * 13);
            bottom.MaxHeight = 9 + amount * 13;
        }
        float baseWind = settings.Wind * 160;
        gustX += gustDirection * 420 * dt;
        if (gustX < -900 || gustX > bounds.Width + 900)
        {
            gustDirection = settings.Wind > 0.05f ? 1 : settings.Wind < -0.05f ? -1 : (rng.Unit() < 0.5f ? -1 : 1);
            gustX = gustDirection > 0 ? -rng.Range(600, 2400) : bounds.Width + rng.Range(600, 2400);
            gustStrength = rng.Range(30, 90) * (0.6f + Abs(settings.Wind));
        }
        StepFlakes(input, enabled, baseWind, flurry);
        if (!input.World.ReduceMotion)
            Sweep(input);
        StepParticles(dt, baseWind, enabled);

        if (!enabled)
        {
            foreach (var pile in piles.Values)
                pile.Field.Melt(24 * dt);
            foreach (var id in piles.Where(pair => pair.Value.Field.IsEmpty).Select(pair => pair.Key).ToArray())
                piles.Remove(id);
        }
        if (bottom is { } field && (!enabled || !settings.SettleAtBottom))
        {
            field.Melt((enabled ? 30 : 24) * dt);
            if (field.IsEmpty)
                bottom = null;
        }
        if (enabled && ++frame % 3 == 0)
        {
            foreach (var pile in piles.Values)
                pile.Field.Relax();
            bottom?.Relax(0.9f);
        }

        capOpacity = enabled && settings.CapTopEdge ? 1 : Max(0, capOpacity - dt * 2);
        Draw(batch);
        return enabled || flakes.Count > 0 || particles.Count > 0 || piles.Count > 0 || bottom != null || capOpacity > 0
            ? SceneActivity.Animating : SceneActivity.Idle;
    }

    private Flake MakeFlake(bool anywhere)
    {
        var kind = FlakeKind.Soft;
        float depth = Pow(rng.Unit(), 0.6f);
        float baseSize = 3.2f + settings.FlakeSize * 8;
        float size = baseSize * (0.5f + 0.5f * depth) * rng.Range(0.75f, 1.25f);
        float speed = (22 + settings.FallSpeed * 150) * (0.4f + 0.75f * depth) * rng.Range(0.85f, 1.15f);
        if (rng.Unit() < 0.025f)
        {
            kind = FlakeKind.Bokeh;
            depth = 1;
            size = baseSize * rng.Range(2.6f, 4.2f);
            speed *= 1.7f;
        }
        else if (size > 5.5f && rng.Unit() < 0.55f)
        {
            kind = FlakeKind.Crystal;
            size *= 1.35f;
        }
        float y = anywhere ? rng.Range(0, bounds.Height) : bounds.Height + size + rng.Range(0, 80);
        return new()
        {
            Position = new(rng.Range(-60, bounds.Width + 60), y),
            Velocity = new(0, -speed),
            Size = size,
            Depth = depth,
            Speed = speed,
            Phase = rng.Range(0, 2 * PI),
            SwayRate = rng.Range(0.6f, 1.8f),
            Rotation = rng.Range(0, 2 * PI),
            Spin = rng.Signed() * 1.2f,
            Kind = kind
        };
    }

    private void StepFlakes(FrameInput input, bool enabled, float baseWind, bool flurry)
    {
        float dt = input.Dt;
        float time = (float)input.Time;
        float repel = input.World.ReduceMotion ? 0 : settings.RepelStrength;
        float reach = (60 + repel * 90) * (input.CursorVelocity.Length() > 500 ? 1.7f : 1);
        float ease = Min(1, dt * 1.6f);
        for (int i = 0; i < flakes.Count;)
        {
            var f = flakes[i];
            float d = f.Depth;
            float gust = (f.Position.X - gustX) / 340;
            float wind = baseWind + gustStrength * gustDirection * Exp(-gust * gust);
            if (flurry)
                wind += 170 * Sin(f.Position.Y * 0.012f + time * 2.1f);
            float sway = Sin(time * f.SwayRate + f.Phase) * 16 * (0.4f + d);
            var target = new Vector2(wind * (0.3f + 0.7f * d) + sway, -f.Speed);
            f.Velocity += (target - f.Velocity) * ease;

            if (repel > 0)
            {
                var delta = f.Position - input.Cursor;
                float squared = delta.LengthSquared();
                if (squared > 1 && squared < reach * reach)
                {
                    float distance = Sqrt(squared);
                    float falloff = 1 - distance / reach;
                    float weight = falloff * falloff * (0.3f + 0.7f * d);
                    f.Velocity += delta / distance * (weight * repel * 900 * dt) + input.CursorVelocity * (weight * 0.1f);
                }
            }

            float previousY = f.Position.Y;
            f.Position += f.Velocity * dt;
            f.Rotation += f.Spin * dt;
            if (f.Position.X < -140)
                f.Position.X += bounds.Width + 260;
            else if (f.Position.X > bounds.Width + 140)
                f.Position.X -= bounds.Width + 260;
            bool gone = f.Position.Y < -f.Size * 2;
            if (enabled && f.Kind != FlakeKind.Bokeh && d > 0.5f)
                gone |= Land(f.Position, previousY, f.Size * f.Size * 0.14f);
            if (gone)
            {
                if (i >= desiredCount)
                {
                    flakes.RemoveUnordered(i);
                    continue;
                }
                f = MakeFlake(false);
            }
            flakes[i++] = f;
        }
    }

    private bool Land(Vector2 p, float previousY, float area)
    {
        if (settings.SettleAtBottom && bottom is { } field && field.Contains(p.X) &&
            p.Y <= field.BaseY + field.HeightAt(p.X))
        {
            field.Deposit(p.X, area);
            return true;
        }

        Pile? hit = null;
        float highest = float.NegativeInfinity;
        foreach (var pile in piles.Values)
        {
            var column = pile.Field;
            if (p.X < column.OriginX || p.X >= column.OriginX + pile.Width || !pile.IsVisible(p.X))
                continue;
            float top = column.BaseY + column.HeightAt(p.X);
            if (previousY >= top - 1 && p.Y <= top && top > highest)
            {
                highest = top;
                hit = pile;
            }
        }
        if (hit is null)
            return false;
        hit.Field.Deposit(p.X, area);
        return true;
    }

    private void SyncPiles(WorldSnapshot world, float elapsed)
    {
        if (!allowsWindowPiles || !settings.SettleOnWindows)
        {
            foreach (var id in piles.Keys.ToArray())
                Release(id, Vector2.Zero);
            return;
        }

        var seen = new HashSet<nint>();
        float maxHeight = 7 + settings.FlakeSize * 9;
        foreach (var window in world.Windows)
        {
            float top = window.Frame.Top - bounds.Y;
            float x = window.Frame.X - bounds.X;
            float width = window.Frame.Width;
            if (top <= 0 || top >= highestSurface || x + width <= 0 || x >= bounds.Width)
                continue;
            seen.Add(window.Id);
            var visible = window.VisibleTop.Select(range => new EdgeRange(range.Start - bounds.X, range.End - bounds.X)).ToArray();
            if (piles.TryGetValue(window.Id, out var pile))
            {
                var moved = new Vector2(x - pile.Field.OriginX, top - pile.Field.BaseY);
                if (Abs(moved.X) <= 0.5f && Abs(moved.Y) <= 0.5f && Abs(width - pile.Width) <= 0.5f)
                {
                    pile.Field.MaxHeight = maxHeight;
                    piles[window.Id] = pile with { Visible = visible };
                    continue;
                }
                Release(window.Id, moved / elapsed);
            }
            piles[window.Id] = new(new(x, width, top, maxHeight), width, visible);
        }
        foreach (var id in piles.Keys.Where(id => !seen.Contains(id)).ToArray())
            Release(id, Vector2.Zero);
    }

    private void Release(nint id, Vector2 velocity)
    {
        var pile = piles[id];
        piles.Remove(id);
        var carry = Vector2.Clamp(velocity * 0.45f, new(-900), new(900));
        foreach (var (x, height) in pile.Field.Clear())
        {
            if (!pile.IsVisible(x))
                continue;
            int count = Math.Min(4, (int)Ceiling(height * Heightfield.BinWidth / 7));
            for (int i = 0; i < count; i++)
                Spawn(false, new(x + rng.Signed() * 1.5f, pile.Field.BaseY + rng.Unit() * height),
                    carry + new Vector2(rng.Signed() * 30, rng.Range(-10, 50)), rng.Range(2.2f, 4.4f), 6);
        }
    }

    private void Sweep(FrameInput input)
    {
        float speed = input.CursorVelocity.Length();
        if (speed <= 30)
            return;
        var c = input.Cursor;
        float radius = 14 + Min(speed * 0.02f, 20);
        float fraction = Min(1, (0.15f + speed / 1100) * input.Dt * 14);
        if (bottom is { } field)
            Scoop(field);
        foreach (var pile in piles.Values)
            if (pile.IsVisible(c.X))
                Scoop(pile.Field);

        void Scoop(Heightfield field)
        {
            if (c.X <= field.OriginX - radius || c.X >= field.MaxX + radius ||
                c.Y <= field.BaseY - 10 || c.Y >= field.BaseY + field.MaxHeight + 14)
                return;
            float area = field.Scoop(c.X, radius, fraction, c.Y);
            if (area <= 0)
                return;
            for (int i = 0; i < Math.Min(30, (int)(area / 6) + 1); i++)
                Spawn(false, new(c.X + rng.Signed() * radius, field.BaseY + rng.Range(0, 8)),
                    input.CursorVelocity * rng.Range(0.35f, 0.65f) + new Vector2(rng.Signed() * 40, rng.Range(40, 170)),
                    rng.Range(1.8f, 3.8f), 6);
        }
    }

    private void Spawn(bool puff, Vector2 p, Vector2 v, float size, float life)
    {
        if (particles.Count < 6000)
            particles.Add(new() { Puff = puff, Position = p, Velocity = v, Size = size, Life = life, MaxLife = life });
    }

    private void StepParticles(float dt, float wind, bool enabled)
    {
        for (int i = 0; i < particles.Count;)
        {
            var p = particles[i];
            p.Life -= dt;
            bool dead = p.Life <= 0;
            float previousY = p.Position.Y;
            if (p.Puff)
            {
                p.Velocity *= 1 - 2.5f * dt;
                p.Velocity.Y += 12 * dt;
            }
            else
            {
                p.Velocity.Y -= 900 * dt;
                p.Velocity *= 1 - 0.7f * dt;
                p.Velocity.X += wind * 0.3f * dt;
            }
            p.Position += p.Velocity * dt;
            if (!p.Puff)
            {
                if (p.Position.Y < -10)
                    dead = true;
                else if (enabled && p.Velocity.Y < 0 && Land(p.Position, previousY, p.Size * p.Size * 0.6f))
                {
                    dead = true;
                    if (p.Velocity.Y < -160)
                        for (int j = 0; j < 3; j++)
                            Spawn(true, p.Position, new(rng.Signed() * 45, rng.Range(10, 45)),
                                rng.Range(2, 4), rng.Range(0.3f, 0.55f));
                }
            }
            if (dead)
                particles.RemoveUnordered(i);
            else
                particles[i++] = p;
        }
    }

    private void DetectShake(FrameInput input)
    {
        float vx = input.CursorVelocity.X;
        if (Abs(vx) <= 1100 || Sign(vx) == lastShakeSign)
            return;
        lastShakeSign = Sign(vx);
        shakeTimes.Add(input.Time);
        shakeTimes.RemoveAll(t => input.Time - t > 0.9);
        if (shakeTimes.Count < 5 || input.Time <= flurryUntil)
            return;
        shakeTimes.Clear();
        flurryUntil = input.Time + 4;
        for (int i = 0; i < 160; i++)
        {
            var f = MakeFlake(true);
            var (sin, cos) = SinCos(rng.Range(0, 2 * PI));
            var direction = new Vector2(cos, sin);
            f.Position = input.Cursor + direction * rng.Range(5, 40);
            f.Velocity = direction * rng.Range(150, 520);
            flakes.Add(f);
        }
    }

    private void Draw(SpriteBatch batch)
    {
        foreach (var f in flakes)
            if (f.Depth < 0.5f && f.Kind != FlakeKind.Bokeh)
                DrawFlake(f, batch);
        if (capOpacity > 0)
        {
            const float w = Heightfield.BinWidth;
            for (int i = 0; i < cap.Length - 1; i++)
            {
                float left = cap[i], right = cap[i + 1];
                float height = Max(left, right) + 0.6f;
                batch.Add(new(SpriteKind.PileColumn, new((i + 0.5f) * w, bounds.Height - height * 0.5f + 0.3f),
                    new(w + 0.8f, height), new(1, 1, 1, 0.97f * capOpacity), PI, new(right + 0.3f, left + 0.3f, 0, 0)));
            }
            foreach (var (x, length, width) in icicles)
                batch.Add(new(SpriteKind.RoundedRect, new(x, bounds.Height - 2 - length * 0.5f), new(width, length),
                    new(0.86f, 0.93f, 1, 0.85f * capOpacity), parameters: new(width * 0.5f, 0, 0, 0)));
        }
        if (bottom is { } field)
            DrawPile(field, null, batch);
        foreach (var pile in piles.Values)
            DrawPile(pile.Field, pile, batch);
        foreach (var p in particles)
            batch.Add(new(SpriteKind.SoftFlake, p.Position, new(p.Size),
                new(1, 1, 1, p.Puff ? p.Life / p.MaxLife * 0.55f : 0.95f), parameters: new(0.45f, 0, 0, 0)));
        foreach (var f in flakes)
            if (f.Depth >= 0.5f && f.Kind != FlakeKind.Bokeh)
                DrawFlake(f, batch);
        foreach (var f in flakes)
            if (f.Kind == FlakeKind.Bokeh)
                DrawFlake(f, batch);
    }

    private static void DrawFlake(Flake f, SpriteBatch batch)
    {
        float d = f.Depth;
        switch (f.Kind)
        {
            case FlakeKind.Soft:
                batch.Add(new(SpriteKind.SoftFlake, f.Position, new(f.Size),
                    new(0.92f + 0.08f * d, 0.95f + 0.05f * d, 1, 0.5f + 0.5f * d),
                    parameters: new(0.3f + 0.38f * d, 0, 0, 0)));
                break;
            case FlakeKind.Crystal:
                float glint = 0.8f + 0.2f * Cos(f.Rotation * 3);
                batch.Add(new(SpriteKind.Crystal, f.Position, new(f.Size), new(0.95f, 0.98f, 1, (0.45f + 0.5f * d) * glint), f.Rotation));
                if (glint > 0.995f)
                    batch.Add(new(SpriteKind.Sparkle, f.Position, new(f.Size * 1.8f), new(1, 1, 1, 0.8f)));
                break;
            case FlakeKind.Bokeh:
                batch.Add(new(SpriteKind.SoftFlake, f.Position, new(f.Size), new(0.92f, 0.95f, 1, 0.16f)));
                break;
        }
    }

    private static void DrawPile(Heightfield field, Pile? pile, SpriteBatch batch)
    {
        for (int i = 0; i < field.Count; i++)
        {
            float left = field.EdgeHeight(i), right = field.EdgeHeight(i + 1);
            float top = Max(field.Heights[i], Max(left, right));
            float x = field.BinCenter(i);
            if (top <= 0.25f || (pile != null && !pile.IsVisible(x)))
                continue;
            float height = top + 0.6f;
            batch.Add(new(SpriteKind.PileColumn, new(x, field.BaseY + height * 0.5f - 0.3f),
                new(Heightfield.BinWidth + 0.8f, height), new(1, 1, 1, 0.97f),
                parameters: new(left + 0.3f, right + 0.3f, 0, 0)));
        }
    }
}
