namespace Wintry.Platform;

/// <summary>Opt-in trace for test machines: set WINTRY_DEBUG=1 and read %LOCALAPPDATA%\Wintry\debug.log.</summary>
internal static class DebugLog
{
    private static readonly object Gate = new();
    private static readonly string LogPath = global::System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wintry", "debug.log");

    public static bool Enabled { get; } = Environment.GetEnvironmentVariable("WINTRY_DEBUG") is "1" or "true";

    public static void Start()
    {
        if (!Enabled)
            return;
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(global::System.IO.Path.GetDirectoryName(LogPath)!);
                File.WriteAllText(LogPath, "");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        Write($"Wintry {typeof(DebugLog).Assembly.GetName().Version} on {Environment.OSVersion}, " +
            $"{(global::System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture)}");
    }

    public static void Write(string message)
    {
        if (!Enabled)
            return;
        lock (Gate)
        {
            try
            {
                File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss.fff} [{Environment.CurrentManagedThreadId}] {message}{Environment.NewLine}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
