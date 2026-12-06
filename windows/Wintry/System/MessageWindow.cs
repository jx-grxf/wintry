using System.ComponentModel;

namespace Wintry.Platform;

internal sealed class MessageWindow : IDisposable
{
    public const string ClassName = "Wintry.Messages";
    public static readonly uint OpenMessage = Native.RegisterWindowMessage("Wintry.Open.Tray");
    public static readonly uint ShellMessage = Native.RegisterWindowMessage("TaskbarCreated");
    private static readonly Native.WindowProc Handler = OnMessage;
    private static readonly string Registered = Native.RegisterClass(ClassName, Handler);
    private static MessageWindow? current;
    public nint Handle { get; }
    public Action<uint, nuint, nint>? Message { get; set; }

    public MessageWindow()
    {
        Handle = Native.CreateWindowEx(Native.ToolWindow | Native.ExNoActivate, Registered, "", Native.Popup,
            0, 0, 0, 0, 0, 0, Native.GetModuleHandle(null), 0);
        if (Handle == 0)
            throw new Win32Exception();
        current = this;
    }

    private static nint OnMessage(nint hwnd, uint message, nuint wp, nint lp)
    {
        try
        {
            current?.Message?.Invoke(message, wp, lp);
            if (message is 0x0312 or TrayIcon.Message)
                return 0;
        }
        catch (Exception ex)
        {
            global::System.Diagnostics.Trace.TraceError(ex.ToString());
        }
        return Native.DefWindowProc(hwnd, message, wp, lp);
    }

    public void Dispose()
    {
        current = null;
        Native.DestroyWindow(Handle);
    }
}
