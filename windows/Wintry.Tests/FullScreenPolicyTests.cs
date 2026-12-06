namespace Wintry.Tests;

public sealed class FullScreenPolicyTests
{
    private static readonly FullScreenMonitorInfo Primary = new(1, new(0, 0, 1920, 1080));
    private static readonly FullScreenMonitorInfo Secondary = new(2, new(1920, 0, 4480, 1440));

    private static FullScreenWindowCandidate Window(nint handle, FullScreenRect rect, bool caption = false,
        bool maximized = false, bool ignored = false, bool foreground = false) =>
        new(handle, rect, caption, maximized, ignored, foreground);

    [Fact]
    public void BorderlessVideoOnSecondMonitorSuppressesOnlyThatMonitor()
    {
        var youtube = Window(100, Secondary.Pixels);
        var result = FullScreenPolicy.Evaluate(0, [Primary, Secondary], [youtube], foregroundMonitor: Primary.Handle);
        Assert.False(result.PauseAll);
        Assert.False(result.Suppresses(Primary.Handle));
        Assert.True(result.Suppresses(Secondary.Handle));
        Assert.Equal(100, result.Windows![Secondary.Handle]);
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
        var maximized = Window(101, Primary.Pixels, caption: true, maximized: true, foreground: true);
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
    public void BusyNotificationStateAloneNeverSuppresses()
    {
        var normal = Window(103, new(100, 100, 900, 700), caption: true, foreground: true);
        var result = FullScreenPolicy.Evaluate(FullScreenPolicy.NotificationBusy, [Primary, Secondary], [normal], foregroundMonitor: Primary.Handle);
        Assert.False(result.PauseAll);
        Assert.Empty(result.SuppressedMonitors);
    }

    [Fact]
    public void IgnoredShellWindowsDoNotSuppress()
    {
        var desktop = Window(102, Primary.Pixels, ignored: true, foreground: true);
        var result = FullScreenPolicy.Evaluate(0, [Primary, Secondary], [desktop], foregroundMonitor: Primary.Handle);
        Assert.False(result.PauseAll);
        Assert.False(result.Suppresses(Primary.Handle));
        Assert.False(result.Suppresses(Secondary.Handle));
    }

    [Fact]
    public void BorderlessWindowHiddenBehindMaximizedAppDoesNotSuppress()
    {
        var browser = Window(110, Primary.Pixels, caption: true, maximized: true, foreground: true);
        var helper = Window(111, Primary.Pixels);
        var result = FullScreenPolicy.Evaluate(0, [Primary], [browser, helper]);
        Assert.Empty(result.SuppressedMonitors);
    }

    [Fact]
    public void SmallWindowAboveFullScreenVideoDoesNotEndSuppression()
    {
        var pictureInPicture = Window(120, new(1500, 800, 1900, 1060));
        var video = Window(121, Primary.Pixels);
        var result = FullScreenPolicy.Evaluate(0, [Primary], [pictureInPicture, video]);
        Assert.True(result.Suppresses(Primary.Handle));
    }

    [Fact]
    public void LargeNormalWindowAboveFullScreenVideoEndsSuppression()
    {
        var editor = Window(130, new(0, 0, 1600, 1000), caption: true, foreground: true);
        var video = Window(131, Primary.Pixels);
        var result = FullScreenPolicy.Evaluate(0, [Primary], [editor, video]);
        Assert.False(result.Suppresses(Primary.Handle));
    }

    [Fact]
    public void StabilizerWaitsBeforeSuppressingAndReleasesAtOnce()
    {
        var stabilizer = new FullScreenStabilizer(500);
        var full = new FullScreenResult(false, [Primary.Handle]);

        Assert.False(stabilizer.Update(full, 0).Suppresses(Primary.Handle));
        Assert.False(stabilizer.Update(full, 250).Suppresses(Primary.Handle));
        Assert.True(stabilizer.Update(full, 500).Suppresses(Primary.Handle));
        Assert.False(stabilizer.Update(FullScreenResult.None, 750).Suppresses(Primary.Handle));
        Assert.False(stabilizer.Update(full, 1000).Suppresses(Primary.Handle));
    }

    [Fact]
    public void StabilizerIgnoresOneTickPopupsThatRepeatEverySecond()
    {
        var stabilizer = new FullScreenStabilizer(500);
        var popup = new FullScreenResult(false, [Primary.Handle]);
        for (long t = 0; t < 5000; t += 250)
        {
            var raw = t % 1000 == 0 ? popup : FullScreenResult.None;
            Assert.False(stabilizer.Update(raw, t).Suppresses(Primary.Handle));
        }
    }

    [Fact]
    public void StabilizerDelaysPauseAllToo()
    {
        var stabilizer = new FullScreenStabilizer(500);
        var game = FullScreenPolicy.Evaluate(FullScreenPolicy.NotificationD3DFullScreen, [Primary, Secondary], []);
        Assert.False(stabilizer.Update(game, 0).PauseAll);
        Assert.True(stabilizer.Update(game, 600).PauseAll);
        Assert.False(stabilizer.Update(FullScreenResult.None, 700).PauseAll);
    }
}
