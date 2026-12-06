using Microsoft.Win32;

namespace Wintry.Platform;

internal static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("Wintry") is string;
        }
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (!enabled)
        {
            key.DeleteValue("Wintry", false);
            return;
        }
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Wintry's executable path is unavailable.");
        key.SetValue("Wintry", $"\"{exe}\" --background", RegistryValueKind.String);
    }
}
