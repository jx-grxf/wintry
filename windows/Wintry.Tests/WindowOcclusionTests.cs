namespace Wintry.Tests;

public sealed class WindowOcclusionTests
{
    [Fact]
    public void ForegroundWindowSplitsBackgroundEdgeAndRemovesSlivers()
    {
        var windows = WindowOcclusion.Build(
        [
            (1, new DipRect(3, 10, 17, 50)),
            (2, new DipRect(40, 35, 40, 30)),
            (3, new DipRect(0, 0, 100, 40))
        ]);
        Assert.Equal(new[] { new EdgeRange(20, 40), new EdgeRange(80, 100) }, windows[2].VisibleTop);
    }

    [Fact]
    public void WindowsBelowOrFarAboveDoNotOccludeTheTopEdge()
    {
        var windows = WindowOcclusion.Build(
        [
            (1, new DipRect(0, 0, 100, 30)),
            (2, new DipRect(0, 70, 100, 30)),
            (3, new DipRect(0, 0, 100, 40))
        ]);
        Assert.Equal([new EdgeRange(0, 100)], windows[2].VisibleTop);
    }
}
