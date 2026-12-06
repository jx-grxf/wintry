using System.Numerics;

namespace Wintry.Core;

public readonly record struct DipRect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Top => Y + Height;
    public Vector2 Size => new(Width, Height);
    public bool Contains(Vector2 p, float margin = 0) =>
        p.X >= X - margin && p.X <= Right + margin && p.Y >= Y - margin && p.Y <= Top + margin;
}

public readonly record struct EdgeRange(float Start, float End)
{
    public bool Contains(float x) => x >= Start && x <= End;
}

public sealed record TrackedWindow(nint Id, DipRect Frame, IReadOnlyList<EdgeRange> VisibleTop);
public readonly record struct PowerState(bool Saving, bool DisplaysAsleep);
public sealed record WorldSnapshot
{
    public WintrySettings Settings { get; init; } = new();
    public IReadOnlyList<TrackedWindow> Windows { get; init; } = [];
    public int WindowsGeneration { get; init; }
    public PowerState Power { get; init; }
    public bool ReduceMotion { get; init; }
}

public sealed class SharedState
{
    private readonly object gate = new();
    private WorldSnapshot world = new();
    private Vector2 cursor = new(-10_000);

    public WorldSnapshot Read() { lock (gate) return world; }
    public void Update(Func<WorldSnapshot, WorldSnapshot> change) { lock (gate) world = change(world); }
    public Vector2 CursorLocation
    {
        get { lock (gate) return cursor; }
        set { lock (gate) cursor = value; }
    }
}

public static class WindowOcclusion
{
    public const float PileBand = 26;

    public static List<EdgeRange> Subtract(EdgeRange cut, IReadOnlyList<EdgeRange> ranges)
    {
        var visible = new List<EdgeRange>();
        foreach (var range in ranges)
        {
            if (cut.End <= range.Start || cut.Start >= range.End)
            {
                visible.Add(range);
                continue;
            }

            if (cut.Start > range.Start + 4)
                visible.Add(new(range.Start, cut.Start));
            if (cut.End < range.End - 4)
                visible.Add(new(cut.End, range.End));
        }
        return visible;
    }

    public static TrackedWindow[] Build(IReadOnlyList<(nint Id, DipRect Frame)> frontToBack)
    {
        var result = new TrackedWindow[frontToBack.Count];
        for (int i = 0; i < frontToBack.Count; i++)
        {
            var (id, frame) = frontToBack[i];
            List<EdgeRange> visible = [new(frame.X, frame.Right)];
            for (int j = 0; j < i && visible.Count > 0; j++)
            {
                var cover = frontToBack[j].Frame;
                if (cover.Y < frame.Top + PileBand && cover.Top > frame.Top)
                    visible = Subtract(new(cover.X, cover.Right), visible);
            }
            result[i] = new(id, frame, visible);
        }
        return result;
    }
}

public readonly record struct FrameInput(float Dt, double Time, WorldSnapshot World, Vector2 Cursor, Vector2 CursorVelocity);

public enum ActivityKind { Animating, Ambient, Still, Idle }

public readonly record struct SceneActivity(ActivityKind Kind, int Fps = 0)
{
    public static SceneActivity Animating => new(ActivityKind.Animating);
    public static SceneActivity Ambient(int fps) => new(ActivityKind.Ambient, fps);
    public static SceneActivity Still => new(ActivityKind.Still);
    public static SceneActivity Idle => new(ActivityKind.Idle);
}

public interface IScene
{
    int SpriteCapacity { get; }
    SceneActivity Step(FrameInput input, SpriteBatch batch);
    bool WantsWake(Vector2 cursor);
}

internal static class SceneMath
{
    public static void RemoveUnordered<T>(this List<T> list, int index)
    {
        list[index] = list[^1];
        list.RemoveAt(list.Count - 1);
    }
}
