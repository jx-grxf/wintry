using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Velopack;
using Wintry.Platform;

namespace Wintry;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        VelopackApp.Build().Run();
        using var instance = new Mutex(true, @"Local\Wintry.Windows", out bool firstInstance);
        if (!firstInstance)
        {
            var hwnd = Native.FindWindow(MessageWindow.ClassName, null);
            if (hwnd != 0 && !args.Contains("--background"))
                Native.PostMessage(hwnd, MessageWindow.OpenMessage, 0, 0);
            return;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(initialization =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new WintryApplication();
        });
        instance.ReleaseMutex();
    }
}

internal sealed class WintryApplication : Application
{
    private WintryController? controller;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Resources.MergedDictionaries.Add(new XamlControlsResources());
        controller = new WintryController(DispatcherQueue.GetForCurrentThread(), Exit);
        controller.Start();
    }
}
