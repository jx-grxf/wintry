using static System.MathF;

namespace Wintry.Core;

public sealed class Heightfield(float originX, float width, float baseY, float maxHeight)
{
    public const float BinWidth = 3;
    private static readonly float[] Weights = [0.1f, 0.2f, 0.4f, 0.2f, 0.1f];
    private readonly float[] heights = new float[Math.Max(1, (int)Ceiling(width / BinWidth))];

    public float OriginX { get; } = originX;
    public float BaseY { get; } = baseY;
    public float MaxHeight { get; set; } = maxHeight;
    public int Count => heights.Length;
    public float Width => Count * BinWidth;
    public float MaxX => OriginX + Width;
    public float Total { get; private set; }
    public bool IsEmpty => Total < 0.5f;
    public ReadOnlySpan<float> Heights => heights;
    public bool Contains(float x) => x >= OriginX && x < MaxX;
    public float BinCenter(int i) => OriginX + (i + 0.5f) * BinWidth;

    public float HeightAt(float x)
    {
        float f = (x - OriginX) / BinWidth - 0.5f;
        int i = (int)Floor(f);
        float a = heights[Math.Clamp(i, 0, Count - 1)];
        float b = heights[Math.Clamp(i + 1, 0, Count - 1)];
        return a + (b - a) * (f - i);
    }

    public float EdgeHeight(int i) =>
        ((i > 0 ? heights[i - 1] : 0) + (i < Count ? heights[i] : 0)) * 0.5f;

    private float Limit(int i) => Min(MaxHeight, Math.Min(i, Count - 1 - i) * BinWidth * 0.8f + 0.6f);

    public float Deposit(float x, float area)
    {
        if (!Contains(x) || area <= 0)
            return area;

        int i = (int)((x - OriginX) / BinWidth);
        float spilled = 0;
        float rise = area / BinWidth;
        for (int offset = -2; offset <= 2; offset++)
        {
            int j = i + offset;
            float share = rise * Weights[offset + 2];
            if (j < 0 || j >= Count)
            {
                spilled += share * BinWidth;
                continue;
            }

            float add = Min(Max(0, Limit(j) - heights[j]), share);
            heights[j] += add;
            Total += add;
            spilled += (share - add) * BinWidth;
        }

        return spilled;
    }

    public void Relax(float maxSlope = 1.1f)
    {
        if (Count <= 2)
            return;
        // A window edge has no neighbour outside the field. Reflect the
        // diffusion there so repeated relaxation conserves deposited snow.
        float previous = heights[1];
        for (int i = 1; i < Count - 1; i++)
        {
            float current = heights[i];
            float next = i == Count - 2 ? current : heights[i + 1];
            heights[i] = current + 0.12f * (previous + next - 2 * current);
            previous = current;
        }

        float maxStep = maxSlope * BinWidth;
        for (int i = 0; i < Count - 1; i++)
        {
            float diff = heights[i] - heights[i + 1];
            float move = (diff - Math.Clamp(diff, -maxStep, maxStep)) * 0.5f;
            move = Math.Clamp(move, -Max(0, Limit(i) - heights[i]), Max(0, Limit(i + 1) - heights[i + 1]));
            heights[i] -= move;
            heights[i + 1] += move;
        }
    }

    public float Scoop(float x, float radius, float fraction, float? below = null)
    {
        if (radius <= 0)
            return 0;
        int lo = Math.Max(0, (int)((x - radius - OriginX) / BinWidth));
        int hi = Math.Min(Count - 1, (int)((x + radius - OriginX) / BinWidth));
        float removed = 0;
        for (int i = lo; i <= hi; i++)
        {
            float d = Abs(BinCenter(i) - x) / radius;
            if (d >= 1)
                continue;
            float take = heights[i] * Math.Clamp(fraction, 0, 1) * (1 - d * d);
            if (below is { } y)
                take = Min(take, Max(0, heights[i] - Max(0, y - BaseY)));
            heights[i] -= take;
            Total -= take;
            removed += take * BinWidth;
        }
        return removed;
    }

    public void Melt(float amount)
    {
        Total = 0;
        for (int i = 0; i < Count; i++)
        {
            heights[i] = Max(0, heights[i] - amount);
            Total += heights[i];
        }
    }

    public List<(float X, float Height)> Clear()
    {
        var columns = new List<(float, float)>();
        for (int i = 0; i < Count; i++)
            if (heights[i] > 0.3f)
                columns.Add((BinCenter(i), heights[i]));
        Array.Clear(heights);
        Total = 0;
        return columns;
    }
}
