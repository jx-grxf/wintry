namespace Wintry.Tests;

public sealed class FullScreenPolicyTests
{
    private static readonly FullScreenMonitorInfo Primary = new(1, new(0, 0, 1920, 1080));
    private static readonly FullScreenMonitorInfo Secondary = new(2, new(1920, 0, 4480, 1440));

    [Fact]
    public void BorderlessVideoOnSecondMonitorSuppressesOnlyThatMonitor()
    {
        var youtube = new FullScreenWindowCandidate(100, Secondary.Pixels, HasCaption: false, IsMaximized: false, IsIgnored: false, IsForeground: false);
        var result = FullScreenPolicy.Evaluate(0, [Primary, Secondary], [youtube], foregroundMonitor: Primary.Handle);
        Assert.False(result.PauseAll);
        Assert.False(result.Suppresses(Primary.Handle));
        Assert.True(result.Suppresses(Secondary.Handle));
    }

    [Fact]
    public void ExclusiveD3DGamePausesAllMonitors()
    {
        var result = FullScreenPolicy.Evaluate(FullScreenPolicy.NotificationD3DFullScreen, [Primary, Secondary], []);
        Assert.True(result.PauseAll);
        Assert.True(result.Suppresses(Primary.Handle));
        Assert.True(result.Suppresses(Secondary.Handle));
    }

    [Fact]
    public void MaximizedWindowWithCaptionDoesNotSuppressEvenWithAutoHideTaskbar()
    {
        var maximized = new FullScreenWindowCandidate(101, Primary.Pixels, HasCaption: true, IsMaximized: true, IsIgnored: false, IsForeground: true);
        var result = FullScreenPolicy.Evaluate(0, [Primary, Secondary], [maximized], foregroundMonitor: Primary.Handle);
        Assert.False(result.PauseAll);
        Assert.False(result.Suppresses(Primary.Handle));
        Assert.False(result.Suppresses(Secondary.Handle));
    }

    [Fact]
    public void PresentationModeWithoutBorderlessWindowSuppressesForegroundMonitorOnly()
    {
        var result = FullScreenPolicy.Evaluate(FullScreenPolicy.NotificationPresentationMode, [Primary, Secondary], [], foregroundMonitor: Secondary.Handle);
        Assert.False(result.PauseAll);
        Assert.False(result.Suppresses(Primary.Handle));
        Assert.True(result.Suppresses(Secondary.Handle));
    }

    [Fact]
    public void IgnoredShellWindowsDoNotSuppress()
    {
        var desktop = new FullScreenWindowCandidate(102, Primary.Pixels, HasCaption: false, IsMaximized: false, IsIgnored: true, IsForeground: true);
        var result = FullScreenPolicy.Evaluate(0, [Primary, Secondary], [desktop], foregroundMonitor: Primary.Handle);
        Assert.False(result.PauseAll);
        Assert.False(result.Suppresses(Primary.Handle));
        Assert.False(result.Suppresses(Secondary.Handle));
    }
}
