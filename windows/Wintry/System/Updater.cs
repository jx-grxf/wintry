using System.Runtime.InteropServices;
using Velopack;
using Velopack.Sources;

namespace Wintry.Platform;

internal sealed class Updater
{
    private readonly UpdateManager manager = new(new GithubSource("https://github.com/jx-grxf/wintry", null, false),
        new UpdateOptions { ExplicitChannel = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "win-arm64" : "win-x64" });
    private UpdateInfo? update;
    private bool busy;
    public bool CanInstall => update is not null;
    public string Status { get; private set; } = "";

    public async Task CheckAsync()
    {
        if (busy)
            return;
        if (!manager.IsInstalled)
        {
            Status = "Automatic updates are available in the installed app.";
            return;
        }
        busy = true;
        try
        {
            update = await manager.CheckForUpdatesAsync();
            Status = update is null ? "Wintry is up to date." : $"Wintry {update.TargetFullRelease.Version} is available.";
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or Velopack.Exceptions.NotInstalledException or TaskCanceledException)
        {
            Status = "Couldn’t check for updates. Try again later.";
            global::System.Diagnostics.Trace.TraceError(ex.ToString());
        }
        finally { busy = false; }
    }

    public async Task InstallAsync()
    {
        if (busy || update is not { } available)
            return;
        busy = true;
        try
        {
            await manager.DownloadUpdatesAsync(available);
            manager.ApplyUpdatesAndRestart(available.TargetFullRelease);
        }
        finally { busy = false; }
    }
}
