using System.Numerics;

namespace Wintry.Tests;

public sealed class SceneTests
{
    private static readonly DipRect Bounds = new(0, 0, 640, 360);
    private static readonly Vector2 Away = new(-10_000);

    [Fact]
    public void SnowEmitsAndDrainsAfterDisabling()
    {
        IScene scene = new SnowScene(Bounds);
        var batch = new SpriteBatch(scene.SpriteCapacity);
        var world = new WorldSnapshot();
        Assert.Equal(SceneActivity.Animating, scene.Step(new(1f / 60, 0, world, Away, default), batch));
        Assert.Contains(batch.Sprites.ToArray(), s => s.Kind == SpriteKind.PileColumn);
        world = world with { Settings = world.Settings with { Snow = world.Settings.Snow with { Enabled = false } } };
        Drain(scene, batch, world, 3000);
    }

    [Theory]
    [InlineData(SnowPreset.Flurries, .15f, .25f, .2f, 0f)]
    [InlineData(SnowPreset.Snowfall, .3f, .3f, .3f, 0f)]
    [InlineData(SnowPreset.Blizzard, .85f, .4f, .75f, .55f)]
    public void SnowPresetsPreservePlacementAndSwitches(SnowPreset preset, float amount, float size, float speed, float wind)
    {
        var snow = new SnowSettings { Enabled = false, Placement = OverlayPlacement.Desktop }.Apply(preset);
        Assert.Equal((amount, size, speed, wind), (snow.Amount, snow.FlakeSize, snow.FallSpeed, snow.Wind));
        Assert.False(snow.Enabled);
        Assert.Equal(OverlayPlacement.Desktop, snow.Placement);
    }

    [Fact]
    public void LightsShowCableGlassAndSpillAndSettleWhenSteady()
    {
        var scene = new LightsScene(Bounds, _ => new(new(0, 150), new(640, 150), new(0, -1)), w => w.Settings.TopLights);
        var batch = new SpriteBatch(scene.SpriteCapacity);
        var world = new WorldSnapshot { Settings = new() { TopLights = new() { Pattern = LightPattern.Steady } } };
        Assert.Equal(SceneActivity.Still, scene.Step(new(1f / 60, 0, world, Away, default), batch));
        var kinds = batch.Sprites.ToArray().Select(s => s.Kind).ToHashSet();
        Assert.Subset(kinds, new HashSet<SpriteKind> { SpriteKind.Tube, SpriteKind.Bulb, SpriteKind.Glow, SpriteKind.Light, SpriteKind.Shadow });
        batch.Reset();
        world = world with { Settings = new() { TaskbarLights = new(), TopLights = new() { Enabled = false } } };
        Assert.Equal(SceneActivity.Idle, scene.Step(new(1f / 60, 1, world, Away, default), batch));
        Assert.Equal(0, batch.Count);
    }

    [Fact]
    public void FireworksLaunchAndFinish()
    {
        var scene = new FireworksScene(Bounds, 3, 0.6f);
        var batch = new SpriteBatch(scene.SpriteCapacity);
        var world = new WorldSnapshot();
        bool lit = false;
        for (int i = 0; i < 180; i++)
        {
            batch.Reset();
            scene.Step(new(1f / 60, i / 60d, world, Away, default), batch);
            lit |= batch.Count > 10;
        }
        Assert.True(lit);
        Drain(scene, batch, world, 600);
        Assert.True(scene.IsFinished);
    }

    [Theory]
    [InlineData(PointerEffect.Snowfall)]
    [InlineData(PointerEffect.Sparkles)]
    [InlineData(PointerEffect.Confetti)]
    [InlineData(PointerEffect.Comet)]
    [InlineData(PointerEffect.Fireworks)]
    public void PointerEmitsOnlyWithTravelAndReturnsToIdle(PointerEffect effect)
    {
        var scene = new PointerScene(Bounds);
        var batch = new SpriteBatch(scene.SpriteCapacity);
        var world = new WorldSnapshot { Settings = new() { Pointer = new() { Enabled = true, Effect = effect } } };
        Assert.Equal(SceneActivity.Idle, scene.Step(new(1f / 60, 0, world, new(50, 50), default), batch));
        Assert.Equal(SceneActivity.Animating, scene.Step(new(1f / 60, 1f / 60, world, new(180, 90), new(250, 80)), batch));
        Assert.True(batch.Count > 0);
        Drain(scene, batch, world, 180);
    }

    private static void Drain(IScene scene, SpriteBatch batch, WorldSnapshot world, int maxFrames)
    {
        for (int i = 0; i < maxFrames; i++)
        {
            batch.Reset();
            if (scene.Step(new(1f / 60, 10 + i / 60d, world, Away, default), batch) == SceneActivity.Idle)
            {
                Assert.Equal(0, batch.Count);
                return;
            }
        }
        Assert.Fail("The scene did not become idle.");
    }
}
