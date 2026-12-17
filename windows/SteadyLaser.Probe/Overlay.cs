using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using SteadyLaser.Core;

namespace SteadyLaser.Probe;

/// <summary>How the overlay windows are made. The probe tries the next one if
/// the laser doesn't show.</summary>
internal enum OverlayRecipe
{
    /// <summary>Layered at full opacity, without a bitmap of its own.</summary>
    LayeredNoBitmap,
    /// <summary>The same, never told its opacity.</summary>
    LayeredNoBitmapUnset,
    /// <summary>Layered with the bitmap Windows gives every window.</summary>
    LayeredWithBitmap,
}

internal sealed record FrameTimes(double AverageMs, double MedianMs, double P99Ms, double MaxMs, int Frames, int Late);

/// <summary>One click-through window per monitor above everything else, with
/// the laser drawn on it, following the cursor or a path of its own.</summary>
internal sealed class Overlay : IDisposable
{
    private const string ClassName = "SteadyLaserProbeOverlay";
    private static Native.WndProc? _wndProc;   // Windows keeps the pointer: it must never be collected
    private static Overlay? _current;

    private sealed record Pane(MonitorInfo Monitor, nint Window, nint Absorber, LaserSurface Surface);

    private readonly List<Pane> _panes = [];
    private readonly Settings _settings;
    private readonly LaserEngine _engine;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private readonly Screen[] _screens;
    private volatile bool _stop, _styleChanged = true;
    private List<double>? _times;
    private volatile Func<double, Point2>? _path;

    /// <summary>Held around every use of the engine: the drawing thread updates it.</summary>
    public Lock Gate { get; } = new();

    public int Clicks { get; private set; }
    public int MouseMoves { get; private set; }
    public bool HidesOwnCursor { get; set; }
    public string Adapters => string.Join(", ", _panes.Select(p => p.Surface.Adapter).Distinct());

    public Overlay(OverlayRecipe recipe, IReadOnlyList<MonitorInfo> monitors, LaserEngine engine, Settings settings)
    {
        (_engine, _settings) = (engine, settings);
        _screens = [.. monitors.Select(m => m.ToScreen())];
        _current = this;
        Register();
        try
        {
            foreach (var m in monitors) _panes.Add(MakePane(m, recipe));
        }
        catch
        {
            DestroyWindows();
            throw;
        }
        engine.Wake += Wake;
        settings.Changed += StyleChanged;
        _thread = new Thread(DrawLoop) { IsBackground = true, Name = "laser", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    private static Pane MakePane(MonitorInfo m, OverlayRecipe recipe)
    {
        var window = Create(m.Bounds, Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT
            | (recipe == OverlayRecipe.LayeredWithBitmap ? 0 : Native.WS_EX_NOREDIRECTIONBITMAP));
        if (recipe != OverlayRecipe.LayeredNoBitmapUnset) Native.SetLayeredWindowAttributes(window, 0, 255, Native.LWA_ALPHA);
        // The fallback for taking the mouse: a window too faint to see.
        var absorber = Create(m.Bounds, Native.WS_EX_LAYERED);
        Native.SetLayeredWindowAttributes(absorber, 0, 1, Native.LWA_ALPHA);
        var surface = new LaserSurface(window, m.Bounds, m.Scale);
        Native.ShowWindow(window, Native.SW_SHOWNOACTIVATE);
        return new Pane(m, window, absorber, surface);
    }

    private void Wake() => _wake.Set();

    private void StyleChanged()
    {
        _styleChanged = true;
        _wake.Set();
    }

    // Windows

    private static void Register()
    {
        if (_wndProc is not null) return;
        _wndProc = Procedure;
        var c = new Native.WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<Native.WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = Native.GetModuleHandleW(null),
            lpszClassName = ClassName,
        };
        if (Native.RegisterClassExW(ref c) == 0) throw new Win32Exception();
    }

    private static nint Create(Rect2 r, int exStyle)
    {
        var hwnd = Native.CreateWindowExW(
            exStyle | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE,
            ClassName, "Steady Laser", Native.WS_POPUP,
            (int)r.X, (int)r.Y, (int)r.Width, (int)r.Height, 0, 0, Native.GetModuleHandleW(null), 0);
        return hwnd != 0 ? hwnd : throw new Win32Exception();
    }

    private static nint Procedure(nint hwnd, uint message, nint w, nint l)
    {
        switch ((int)message)
        {
            case Native.WM_MOUSEACTIVATE:
                return Native.MA_NOACTIVATE;
            case Native.WM_NCHITTEST:
                return Native.HTCLIENT;
            case Native.WM_SETCURSOR when _current is { HidesOwnCursor: true }:
                Native.SetCursor(0);
                return 1;
            case Native.WM_MOUSEMOVE when _current is { } o:
                o.MouseMoves++;
                break;
            case Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN when _current is { } o:
                o.Clicks++;
                break;
        }
        return Native.DefWindowProcW(hwnd, message, w, l);
    }

    public bool Owns(nint hwnd) => _panes.Any(p => p.Window == hwnd || p.Absorber == hwnd);

    /// <summary>Takes the mouse from what's underneath, or lets it through again.</summary>
    /// <param name="withAbsorber">By the fallback window instead of the overlay itself.</param>
    public void Absorb(bool absorb, bool withAbsorber = false)
    {
        foreach (var p in _panes)
        {
            Native.ShowWindow(p.Absorber, absorb && withAbsorber ? Native.SW_SHOWNOACTIVATE : Native.SW_HIDE);
            var style = Native.GetWindowLongPtr(p.Window, Native.GWL_EXSTYLE);
            var wanted = absorb && !withAbsorber ? style & ~(nint)Native.WS_EX_TRANSPARENT : style | Native.WS_EX_TRANSPARENT;
            if (wanted == style) continue;
            Native.SetWindowLongPtr(p.Window, Native.GWL_EXSTYLE, wanted);
            Native.SetWindowPos(p.Window, 0, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
        }
    }

    /// <summary>Puts the overlays back above other topmost windows.</summary>
    public void Raise()
    {
        foreach (var p in _panes)
            foreach (var window in new[] { p.Absorber, p.Window })
                Native.SetWindowPos(window, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    // Drawing

    /// <summary>Follows <paramref name="path"/> (seconds to pixels) instead of the cursor; null goes back.</summary>
    public void Follow(Func<double, Point2>? path)
    {
        _path = path;
        lock (Gate) _engine.CursorMoved();
        _wake.Set();
    }

    public void StartTiming()
    {
        lock (Gate) _times = new List<double>(4096);
    }

    /// <param name="hertz">The screen's, to tell which frames came late.</param>
    public FrameTimes StopTiming(int hertz)
    {
        List<double> times;
        lock (Gate)
        {
            times = _times ?? [];
            _times = null;
        }
        var gaps = times.Skip(1).Zip(times, (b, a) => (b - a) * 1000).ToList();
        if (gaps.Count == 0) return new FrameTimes(0, 0, 0, 0, 0, 0);
        var sorted = gaps.Order().ToList();
        return new FrameTimes(gaps.Average(), sorted[sorted.Count / 2], sorted[(int)(sorted.Count * 0.99)], sorted[^1],
            gaps.Count, gaps.Count(g => g > 1500.0 / Math.Max(hertz, 1)));
    }

    private void DrawLoop()
    {
        try
        {
            var last = default(Point2);
            var active = _panes[0];
            var idle = false;
            while (!_stop)
            {
                // Nothing to animate: only look at the cursor, 30 times a second.
                if (idle && !_wake.WaitOne(33) && Cursor(Report.Now) == last) continue;
                if (_styleChanged)
                {
                    _styleChanged = false;
                    lock (Gate) foreach (var p in _panes) p.Surface.Configure(_settings);
                }

                active.Surface.WaitForFrame();
                var now = Report.Now;
                var cursor = Cursor(now);

                Frame frame;
                TrailPoint[] trail;
                lock (Gate)
                {
                    if (cursor != last) _engine.CursorMoved();
                    last = cursor;
                    frame = _engine.Update(now, cursor, _screens);
                    trail = [.. _engine.Trail];
                }

                var drawn = false;
                foreach (var p in _panes)
                {
                    if (!p.Surface.Draw(frame, trail, now)) continue;
                    drawn = true;
                    if (p.Surface.Shows(frame)) active = p;
                }
                lock (Gate) if (drawn) _times?.Add(Report.Now);
                idle = frame.Idle;
                if (!idle && !drawn) Native.DwmFlush();
            }
        }
        catch (Exception e)
        {
            Report.Error("drawing stopped", e);
        }
    }

    private Point2 Cursor(double now)
    {
        if (_path is { } path) return path(now);
        Native.GetCursorPos(out var c);
        return new Point2(c.X, c.Y);
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        var ended = _thread.Join(2000);
        _engine.Wake -= Wake;
        _settings.Changed -= StyleChanged;
        if (ended) foreach (var p in _panes) p.Surface.Dispose();
        DestroyWindows();
    }

    private void DestroyWindows()
    {
        foreach (var p in _panes)
        {
            Native.DestroyWindow(p.Absorber);
            Native.DestroyWindow(p.Window);
        }
        _panes.Clear();
        if (_current == this) _current = null;
    }
}
