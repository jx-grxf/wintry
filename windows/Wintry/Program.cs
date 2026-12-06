using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.XamlTypeInfo;
using Velopack;
using Wintry.Platform;

namespace Wintry;

internal static class Program
{
    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wintry");
    internal static readonly string CrashLogPath = Path.Combine(LogDirectory, "crash.log");

    [DllImport("Microsoft.ui.xaml.dll")]
    private static extern void XamlCheckProcessRequirements();

    [STAThread]
    public static void Main(string[] args)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogCrash("AppDomain.UnhandledException", e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString()));
        TaskScheduler.UnobservedTaskException += (_, e) =>
            LogCrash("TaskScheduler.UnobservedTaskException", e.Exception);

        try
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

            try
            {
                if (File.Exists(CrashLogPath))
                    File.Delete(CrashLogPath);
            }
            catch { }

            DebugLog.Start();
            XamlCheckProcessRequirements();
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(initialization =>
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
                _ = new WintryApplication();
            });
            instance.ReleaseMutex();
        }
        catch (Exception ex)
        {
            LogCrash("Main", ex);
            throw;
        }
    }

    internal static void LogCrash(string source, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            File.AppendAllText(CrashLogPath, $"[{DateTimeOffset.Now:O}] {source}\n{ex}\n\n");
        }
        catch { }
    }
}

internal sealed class WintryApplication : Application, IXamlMetadataProvider
{
    private readonly XamlControlsXamlMetaDataProvider metadataProvider = new();
    private WintryController? controller;

    public WintryApplication()
    {
        UnhandledException += (_, e) => Program.LogCrash("Application.UnhandledException", e.Exception);
        // Wintry's overlays are plain Win32 windows, so by default XAML would end the app as soon as
        // the welcome, settings or tray window closes. Only Quit may end it.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Resources.MergedDictionaries.Add(new XamlControlsResources());
        Wintry.UI.Theme.Load();
        controller = new WintryController(DispatcherQueue.GetForCurrentThread(), Exit);
        controller.Start();
    }

    public IXamlType GetXamlType(Type type) => metadataProvider.GetXamlType(type);
    public IXamlType GetXamlType(string fullName) => metadataProvider.GetXamlType(fullName);
    public XmlnsDefinition[] GetXmlnsDefinitions() => metadataProvider.GetXmlnsDefinitions();
}
