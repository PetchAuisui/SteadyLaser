using System.ComponentModel;
using System.Runtime.InteropServices;
using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>
/// The overlay's window on one monitor, above everything else, and the laser
/// drawn on it. Clicks go through it, except while it absorbs the mouse.
///
/// It belongs to the UI thread; only <see cref="Surface"/>, <see cref="Show"/>
/// and <see cref="Hide"/> are the drawing thread's.
/// </summary>
internal sealed class OverlayWindow : IDisposable
{
    private const string ClassName = "SteadyLaserOverlay";
    private const uint InPlace = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE;

    private static readonly Native.WndProc Procedure = Handle;   // Windows keeps the pointer: it must never be collected
    private static readonly Dictionary<nint, OverlayWindow> Open = [];
    private static bool _registered;

    private readonly nint _handle;
    private readonly Settings _settings;
    private bool _shown;

    public LaserSurface Surface { get; }

    /// <summary>A click on it while it absorbs the mouse.</summary>
    public event Action? Clicked;

    public OverlayWindow(MonitorInfo monitor, Settings settings)
    {
        _settings = settings;
        Register();
        var bounds = monitor.Bounds;
        _handle = Native.CreateWindowExW(
            Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOREDIRECTIONBITMAP
            | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE,
            ClassName, "Steady Laser", Native.WS_POPUP,
            (int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height, 0, 0, Native.GetModuleHandleW(null), 0);
        if (_handle == 0) throw new Win32Exception();
        Native.SetLayeredWindowAttributes(_handle, 0, 255, Native.LWA_ALPHA);
        try
        {
            Surface = new LaserSurface(_handle, bounds, monitor.Scale);
        }
        catch
        {
            Native.DestroyWindow(_handle);
            throw;
        }
        Open[_handle] = this;
    }

    public bool Is(nint hwnd) => hwnd == _handle;

    /// <summary>Takes the mouse from what's underneath, or lets it through again.</summary>
    public void Absorb(bool absorb)
    {
        var style = Native.GetWindowLongPtr(_handle, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_handle, Native.GWL_EXSTYLE,
            absorb ? style & ~(nint)Native.WS_EX_TRANSPARENT : style | Native.WS_EX_TRANSPARENT);
        Native.SetWindowPos(_handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
            InPlace | Native.SWP_FRAMECHANGED | (absorb ? Native.SWP_SHOWWINDOW : 0));
    }

    // For the drawing thread

    /// <param name="raise">Put it on top again even when it's already shown.</param>
    public void Show(bool raise)
    {
        if (_shown && !raise) return;
        Place(Native.SWP_SHOWWINDOW);
        _shown = true;
    }

    public void Hide()
    {
        if (!_shown) return;
        Place(Native.SWP_HIDEWINDOW);
        _shown = false;
    }

    /// <summary>Without waiting for the UI thread, which may be waiting for this one.</summary>
    private void Place(uint flags) =>
        Native.SetWindowPos(_handle, Native.HWND_TOPMOST, 0, 0, 0, 0, InPlace | Native.SWP_ASYNCWINDOWPOS | flags);

    // Messages

    private static void Register()
    {
        if (_registered) return;
        var c = new Native.WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<Native.WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(Procedure),
            hInstance = Native.GetModuleHandleW(null),
            lpszClassName = ClassName,
        };
        if (Native.RegisterClassExW(ref c) == 0) throw new Win32Exception();
        _registered = true;
    }

    private static nint Handle(nint hwnd, uint message, nint w, nint l)
    {
        const int arrow = 32512;
        var window = Open.GetValueOrDefault(hwnd);
        switch ((int)message)
        {
            case Native.WM_MOUSEACTIVATE:
                return Native.MA_NOACTIVATE;
            case Native.WM_NCHITTEST:
                return Native.HTCLIENT;
            case Native.WM_SETCURSOR:
                Native.SetCursor(window is { _settings.HideCursor: false } ? Native.LoadCursorW(0, arrow) : 0);
                return 1;
            case Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN:
                window?.Clicked?.Invoke();
                return 0;
        }
        return Native.DefWindowProcW(hwnd, message, w, l);
    }

    public void Dispose()
    {
        Surface.Dispose();
        Abandon();
    }

    /// <summary>Closes the window but leaves its surface alone: the drawing
    /// thread hangs and may still be using it.</summary>
    public void Abandon()
    {
        Open.Remove(_handle);
        Native.DestroyWindow(_handle);
    }
}
