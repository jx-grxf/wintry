using System.ComponentModel;
using Wintry.Core;
using Wintry.Platform;

namespace Wintry.Engine;

internal sealed class OverlayWindow : IDisposable
{
    private static readonly Native.WindowProc Handler = OnMessage;
    private static readonly string ClassName = Native.RegisterClass("Wintry.Overlay", Handler);
    private readonly PixelRect frame;
    private readonly OverlayPlacement placement;
    private readonly nint taskbar;
    private readonly nint desktopParent;
    public nint Handle { get; }

    public OverlayWindow(PixelRect frame, OverlayPlacement placement, nint taskbar, nint desktopParent)
    {
        this.frame = frame;
        this.placement = placement;
        this.taskbar = taskbar;
        this.desktopParent = placement == OverlayPlacement.Desktop ? desktopParent : 0;
        var origin = new PixelRect();
        if (this.desktopParent != 0)
            Native.GetWindowRect(this.desktopParent, out origin);
        // WS_EX_TRANSPARENT alone doesn't let clicks through: hit testing only skips a window that is
        // also layered, and HTTRANSPARENT only forwards to windows of our own thread. Without
        // WS_EX_LAYERED a full-screen overlay swallows every click on the desktop.
        uint exStyle = Native.NoRedirectionBitmap | Native.Transparent | Native.ToolWindow | Native.ExNoActivate;
        if (this.desktopParent == 0)
            exStyle |= Native.Layered;
        Handle = Native.CreateWindowEx(exStyle,
            ClassName, "", this.desktopParent == 0 ? Native.Popup : Native.Child, frame.Left - origin.Left, frame.Top - origin.Top,
            frame.Width, frame.Height, this.desktopParent, 0, Native.GetModuleHandle(null), 0);
        if (Handle == 0)
            throw new Win32Exception();
        // A layered window stays invisible until its attributes are set; full alpha leaves the
        // DirectComposition content untouched.
        if (this.desktopParent == 0 && !Native.SetLayeredWindowAttributes(Handle, 0, 255, 0x2)) // LWA_ALPHA
        {
            var error = new Win32Exception();
            Native.DestroyWindow(Handle);
            throw error;
        }
    }

    public static nint FindDesktopParent()
    {
        var progman = Native.FindWindow("Progman", null);
        if (progman == 0)
            return 0;
        Native.SendMessageTimeout(progman, 0x052C, 0xD, 1, 2, 500, out _);

        nint worker = 0;
        Native.EnumWindows((hwnd, _) =>
        {
            if (Native.FindWindowEx(hwnd, 0, "SHELLDLL_DefView", null) == 0)
                return true;
            worker = Native.FindWindowEx(0, hwnd, "WorkerW", null);
            if (worker == 0 && hwnd == progman)
                worker = Native.FindWindowEx(progman, 0, "WorkerW", null);
            return false;
        }, 0);
        return worker;
    }

    public void Restack()
    {
        if (desktopParent != 0)
            return;
        nint after = placement switch
        {
            OverlayPlacement.AboveEverything => Native.Topmost,
            OverlayPlacement.AboveWindows when Native.IsWindow(taskbar) => taskbar,
            OverlayPlacement.AboveWindows => Native.NotTopmost,
            _ => 1 // HWND_BOTTOM
        };
        Native.SetWindowPos(Handle, after, frame.Left, frame.Top, frame.Width, frame.Height,
            Native.NoActivate | Native.NoMove | Native.NoSize);
    }

    public void SetVisible(bool visible)
    {
        Native.ShowWindow(Handle, visible ? 4 : 0); // SW_SHOWNOACTIVATE
        if (visible)
            Restack();
    }

    private static nint OnMessage(nint hwnd, uint message, nuint wp, nint lp)
    {
        if (message == 0x02E0)
        {
            // Each monitor-specific HWND receives its own DPI notification.
            var router = Native.FindWindow(MessageWindow.ClassName, null);
            if (router != 0)
                Native.PostMessage(router, message, wp, 0);
        }
        return message switch
        {
            0x0084 => -1, // HTTRANSPARENT
            0x0021 => 3, // MA_NOACTIVATE
            _ => Native.DefWindowProc(hwnd, message, wp, lp)
        };
    }

    public void Dispose() => Native.DestroyWindow(Handle);
}
